using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace GameLauncher;

public sealed record SkinCard(string Id, string Name, ImageSource? Art, bool IsRandom = false);

public partial class SkinPickerOverlay : UserControl
{
    private const double CardWidthPx = 190;
    private const double CardArtHeightPx = 330;
    private const double CardLabelHeightPx = 34;
    private const double CardTotalHeightPx = CardArtHeightPx + CardLabelHeightPx;
    private const double DragSpacingPx = 175;

    // Normalized 3D quad dimensions: WPF PerspectiveCamera FieldOfView is horizontal,
    // so for an ~856x394 stage at camera Z=5.2 (FOV 36 deg), visible height at Z=+0.25 is ~1.48 units.
    // QuadHalfH=0.65 makes the active card fill ~88% of the stage height with the full border and label visible.
    private const double QuadHalfH = 0.65;
    private const double QuadHalfW = QuadHalfH * (CardWidthPx / CardTotalHeightPx);

    private static readonly ImageSource RandomCardArt = BuildRandomPortrait();
    private static readonly Brush FocusedCardBorder = MakeGradient("#FFE2A6", "#F7A634", "#9C4308");
    private static readonly Brush UnfocusedCardBorder = MakeGradient("#6B8EB8", "#35537A", "#1E304A");
    private static readonly Brush FocusedLabelBg = Freeze(new SolidColorBrush(Color.FromArgb(0xC8, 0x0A, 0x0D, 0x12)));
    private static readonly Brush UnfocusedLabelBg = Freeze(new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00)));
    private static readonly Brush FocusedLabelFg = Freeze(new SolidColorBrush(Colors.White));
    private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromRgb(0x0C, 0x10, 0x16)));

    private static readonly MeshGeometry3D QuadMesh = BuildQuadMesh();

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }
    private static Brush MakeGradient(string c0, string c1, string c2)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c0), 0.0));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c1), 0.5));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c2), 1.0));
        g.Freeze();
        return g;
    }

    private static MeshGeometry3D BuildQuadMesh()
    {
        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(new Point3D(-QuadHalfW,  QuadHalfH, 0)); // top-left
        mesh.Positions.Add(new Point3D(-QuadHalfW, -QuadHalfH, 0)); // bottom-left
        mesh.Positions.Add(new Point3D( QuadHalfW, -QuadHalfH, 0)); // bottom-right
        mesh.Positions.Add(new Point3D( QuadHalfW,  QuadHalfH, 0)); // top-right

        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(1, 0));

        mesh.TriangleIndices.Add(0);
        mesh.TriangleIndices.Add(1);
        mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0);
        mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(3);
        mesh.Freeze();
        return mesh;
    }

    private sealed class CardVisual
    {
        public required int Index { get; init; }
        public required SkinCard Data { get; init; }
        public required Viewport2DVisual3D Visual3D { get; init; }
        public required Border Root { get; init; }
        public required Border LabelHost { get; init; }
        public required TextBlock Label { get; init; }
        public required AxisAngleRotation3D Rotation { get; init; }
        public required TranslateTransform3D Translation { get; init; }
    }

    private readonly List<CardVisual> _cards = [];
    private readonly Dictionary<Visual3D, int> _visualToIndex = [];

    private Action<string>? _onSelected;
    private double _position;
    private double _targetPosition;
    private bool _animating;
    private bool _pointerDown;
    private bool _dragging;
    private double _dragStartX;
    private double _dragStartPos;
    private double _lastMoveX;
    private DateTime _lastMoveTime;
    private double _velocity;
    private DateTime _lastClickTime;
    private int _lastClickIndex = -1;

    public bool IsOpen => Visibility == Visibility.Visible;

    public SkinPickerOverlay()
    {
        InitializeComponent();
        PreviewKeyDown += Overlay_KeyDown;
    }

    public void Open(string championName, string seatLabel, IReadOnlyList<SkinCard> skins, string currentSkinId, ImageSource? fallbackIcon, Action<string> onSelected)
    {
        _onSelected = onSelected;
        ChampionTitle.Text = $"{championName} ({seatLabel})";

        BuildCarousel(skins, fallbackIcon);

        int initial = 0;
        for (int i = 0; i < skins.Count; i++)
        {
            if (skins[i].Id.Equals(currentSkinId, StringComparison.OrdinalIgnoreCase))
            {
                initial = i;
                break;
            }
        }

        _position = initial;
        _targetPosition = initial;
        StopAnimation();

        Visibility = Visibility.Visible;
        UpdateCarouselLayout();
        Focus();
    }

    public void Close()
    {
        if (!IsOpen) return;
        StopAnimation();
        if (_pointerDown)
        {
            _pointerDown = false;
            _dragging = false;
            Stage.ReleaseMouseCapture();
        }
        Visibility = Visibility.Collapsed;
        _onSelected = null;
    }

    private void BuildCarousel(IReadOnlyList<SkinCard> skins, ImageSource? fallbackIcon)
    {
        // Keep the AmbientLight (index 0), remove previous card Visual3D children.
        while (CarouselViewport.Children.Count > 1)
        {
            CarouselViewport.Children.RemoveAt(CarouselViewport.Children.Count - 1);
        }

        _cards.Clear();
        _visualToIndex.Clear();

        for (int i = 0; i < skins.Count; i++)
        {
            var skin = skins[i];
            ImageSource art = skin.IsRandom
                ? RandomCardArt
                : skin.Art ?? BuildFallbackPortrait(fallbackIcon);

            var image = new Image
            {
                Source = art,
                Stretch = Stretch.UniformToFill
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

            var label = new TextBlock
            {
                Text = skin.Name,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = FocusedLabelFg,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0)
            };

            var labelHost = new Border
            {
                Height = CardLabelHeightPx,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = UnfocusedLabelBg,
                Child = label
            };

            var innerGrid = new Grid();
            innerGrid.Children.Add(image);
            innerGrid.Children.Add(labelHost);

            var border = new Border
            {
                Width = CardWidthPx,
                Height = CardTotalHeightPx,
                Background = CardBg,
                BorderBrush = UnfocusedCardBorder,
                BorderThickness = new Thickness(2.5),
                ClipToBounds = true,
                Child = innerGrid
            };

            var rotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
            var translation = new TranslateTransform3D(0, 0, 0);
            var transformGroup = new Transform3DGroup();
            transformGroup.Children.Add(new RotateTransform3D(rotation));
            transformGroup.Children.Add(translation);

            var mat = new DiffuseMaterial(Brushes.White);
            Viewport2DVisual3D.SetIsVisualHostMaterial(mat, true);

            var visual3D = new Viewport2DVisual3D
            {
                Geometry = QuadMesh,
                Material = mat,
                Visual = border,
                Transform = transformGroup
            };

            CarouselViewport.Children.Add(visual3D);
            _visualToIndex[visual3D] = i;

            _cards.Add(new CardVisual
            {
                Index = i,
                Data = skin,
                Visual3D = visual3D,
                Root = border,
                LabelHost = labelHost,
                Label = label,
                Rotation = rotation,
                Translation = translation
            });
        }
    }

    private void UpdateCarouselLayout()
    {
        for (int i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            double d = i - _position;
            double absD = Math.Abs(d);
            double sign = Math.Sign(d);
            double t = Math.Clamp(absD, 0.0, 1.0);

            // Perspective tilt: left cards angle outward (+50 deg, inner edge taller), right cards angle outward (-50 deg, inner edge taller), center is flat (0 deg).
            double angle = -sign * 50.0 * t;
            double extra = Math.Max(0.0, absD - 1.0);

            // Tight CoverFlow spacing matching the classic League skin selector (~3 stacked cards visible per side).
            double x = sign * (0.56 * t + 0.30 * extra);
            double z = 0.25 * (1.0 - t) + (-0.35 - 0.25 * extra) * t;

            card.Rotation.Angle = angle;
            card.Translation.OffsetX = x;
            card.Translation.OffsetY = 0;
            card.Translation.OffsetZ = z;

            bool focused = absD < 0.5;
            double focusFade = Math.Clamp(1.0 - absD, 0.0, 1.0);
            card.Root.BorderBrush = focused ? FocusedCardBorder : UnfocusedCardBorder;
            card.LabelHost.Opacity = focusFade;
            card.LabelHost.Background = focused ? FocusedLabelBg : UnfocusedLabelBg;
            card.Root.Opacity = Math.Clamp(1.0 - Math.Max(0.0, absD - 1.5) * 0.18, 0.35, 1.0);
        }

        UpdateNavButtons();
    }

    private void UpdateNavButtons()
    {
        int target = _cards.Count == 0
            ? 0
            : Math.Clamp((int)Math.Round(_animating ? _targetPosition : _position), 0, _cards.Count - 1);
        PrevButton.IsEnabled = target > 0;
        NextButton.IsEnabled = target < _cards.Count - 1;
    }

    private int CenteredIndex => _cards.Count == 0 ? 0 : Math.Clamp((int)Math.Round(_position), 0, _cards.Count - 1);

    private void AnimateTo(int index)
    {
        if (_cards.Count == 0) return;
        _targetPosition = Math.Clamp(index, 0, _cards.Count - 1);
        UpdateNavButtons();
        if (!_animating)
        {
            _animating = true;
            CompositionTarget.Rendering += OnRenderTick;
        }
    }

    private void StopAnimation()
    {
        if (!_animating) return;
        _animating = false;
        CompositionTarget.Rendering -= OnRenderTick;
    }

    private void OnRenderTick(object? sender, EventArgs e)
    {
        double diff = _targetPosition - _position;
        if (Math.Abs(diff) < 0.004)
        {
            _position = _targetPosition;
            UpdateCarouselLayout();
            StopAnimation();
            return;
        }
        _position += diff * 0.22;
        UpdateCarouselLayout();
    }

    private void ConfirmSelection()
    {
        if (_cards.Count == 0) return;
        int idx = Math.Clamp((int)Math.Round(_animating ? _targetPosition : _position), 0, _cards.Count - 1);
        string skinId = _cards[idx].Data.Id;
        var callback = _onSelected;
        Close();
        callback?.Invoke(skinId);
    }

    private int? HitTestCard(Point stagePoint)
    {
        int? result = null;
        double bestZ = double.NegativeInfinity;

        VisualTreeHelper.HitTest(
            CarouselViewport,
            null,
            hit =>
            {
                if (hit is RayHitTestResult ray && _visualToIndex.TryGetValue(ray.VisualHit, out int idx))
                {
                    if (ray.PointHit.Z > bestZ)
                    {
                        bestZ = ray.PointHit.Z;
                        result = idx;
                    }
                }
                return HitTestResultBehavior.Continue;
            },
            new PointHitTestParameters(stagePoint));

        return result;
    }

    // ---- Input handling ----

    private void Stage_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_cards.Count == 0) return;
        StopAnimation();
        _pointerDown = true;
        _dragging = false;
        _dragStartX = e.GetPosition(Stage).X;
        _dragStartPos = _position;
        _lastMoveX = _dragStartX;
        _lastMoveTime = DateTime.UtcNow;
        _velocity = 0;
        Stage.CaptureMouse();
        e.Handled = true;
    }

    private void Stage_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_pointerDown) return;
        double x = e.GetPosition(Stage).X;
        double dx = x - _dragStartX;
        if (!_dragging && Math.Abs(dx) > 5) _dragging = true;
        if (!_dragging) return;

        var now = DateTime.UtcNow;
        double dt = (now - _lastMoveTime).TotalSeconds;
        if (dt > 0.001)
            _velocity = (x - _lastMoveX) / dt;
        _lastMoveX = x;
        _lastMoveTime = now;

        double raw = _dragStartPos - dx / DragSpacingPx;
        _position = Math.Clamp(raw, -0.35, _cards.Count - 1 + 0.35);
        UpdateCarouselLayout();
    }

    private void Stage_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pointerDown) return;
        _pointerDown = false;
        Stage.ReleaseMouseCapture();

        if (_dragging)
        {
            _dragging = false;
            double bias = Math.Clamp(-_velocity / 1400.0, -0.65, 0.65);
            int target = Math.Clamp((int)Math.Round(_position + bias), 0, _cards.Count - 1);
            AnimateTo(target);
            return;
        }

        Point pt = e.GetPosition(CarouselViewport);
        if (HitTestCard(pt) is int clicked)
        {
            int current = CenteredIndex;
            if (clicked == current)
            {
                var now = DateTime.UtcNow;
                if (_lastClickIndex == clicked && (now - _lastClickTime).TotalMilliseconds < 420)
                {
                    ConfirmSelection();
                    return;
                }
                _lastClickIndex = clicked;
                _lastClickTime = now;
            }
            else
            {
                _lastClickIndex = clicked;
                _lastClickTime = DateTime.UtcNow;
                AnimateTo(clicked);
            }
        }
    }

    private void Stage_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_cards.Count == 0) return;
        int baseIdx = _animating ? (int)Math.Round(_targetPosition) : CenteredIndex;
        AnimateTo(baseIdx + (e.Delta > 0 ? -1 : 1));
        e.Handled = true;
    }

    private void Overlay_KeyDown(object sender, KeyEventArgs e)
    {
        if (!IsOpen) return;
        int baseIdx = _animating ? (int)Math.Round(_targetPosition) : CenteredIndex;
        switch (e.Key)
        {
            case Key.Left:
                AnimateTo(baseIdx - 1);
                e.Handled = true;
                break;
            case Key.Right:
                AnimateTo(baseIdx + 1);
                e.Handled = true;
                break;
            case Key.Enter:
                ConfirmSelection();
                e.Handled = true;
                break;
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }

    private void Select_Click(object sender, RoutedEventArgs e) => ConfirmSelection();
    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        int baseIdx = _animating ? (int)Math.Round(_targetPosition) : CenteredIndex;
        AnimateTo(baseIdx - 1);
    }
    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        int baseIdx = _animating ? (int)Math.Round(_targetPosition) : CenteredIndex;
        AnimateTo(baseIdx + 1);
    }
    private void Backdrop_MouseDown(object sender, MouseButtonEventArgs e) => Close();
    private void Panel_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private static ImageSource BuildRandomPortrait()
    {
        const double w = 308, h = 560;
        var bg = MakeGradient("#1D2633", "#121821", "#0C1017");
        var qBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD9, 0xA0, 0x43)));
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(bg, null, new RectangleGeometry(new Rect(0, 0, w, h))));

        var qText = new FormattedText("?", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI Semibold"), 140, qBrush, 1);
        group.Children.Add(new GeometryDrawing(qBrush, null,
            qText.BuildGeometry(new Point((w - qText.Width) / 2, (h - qText.Height) / 2))));

        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private static ImageSource BuildFallbackPortrait(ImageSource? icon)
    {
        const double w = 308, h = 560;
        var bg = MakeGradient("#1D2633", "#121821", "#0C1017");
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(bg, null, new RectangleGeometry(new Rect(0, 0, w, h))));
        if (icon != null)
            group.Children.Add(new ImageDrawing(icon, new Rect((w - 160) / 2, (h - 160) / 2, 160, 160)));
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
