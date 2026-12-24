using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GameLauncher;

public sealed record SkinCard(string Id, string Name, ImageSource? Art, bool IsRandom = false);

public partial class SkinPickerOverlay : UserControl
{
    private const double CardWidth = 176;
    private const double CardArtHeight = 316;
    private const double CardLabelHeight = 30;
    private const double CardTotalHeight = CardArtHeight + CardLabelHeight;
    private const double CardSpacing = 196;

    private static readonly ImageSource RandomCardArt = BuildRandomPortrait();

    private sealed class CardVisual
    {
        public required SkinCard Data { get; init; }
        public required Border Root { get; init; }
        public required ScaleTransform Scale { get; init; }
    }

    private readonly List<CardVisual> _cards = [];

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

        BuildStrip(skins, fallbackIcon);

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
        UpdateStripLayout();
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

    private void BuildStrip(IReadOnlyList<SkinCard> skins, ImageSource? fallbackIcon)
    {
        _cards.Clear();
        StripCanvas.Children.Clear();

        for (int i = 0; i < skins.Count; i++)
        {
            var skin = skins[i];
            ImageSource art = skin.IsRandom
                ? RandomCardArt
                : skin.Art ?? BuildFallbackPortrait(fallbackIcon);

            var image = new Image
            {
                Source = art,
                Width = CardWidth - 4,
                Height = CardArtHeight,
                Stretch = Stretch.UniformToFill
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

            var label = new TextBlock
            {
                Text = skin.Name,
                FontSize = 11.5,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0)
            };

            var labelHost = new Border
            {
                Height = CardLabelHeight,
                Background = Brushes.White,
                Child = label
            };

            var stack = new StackPanel();
            stack.Children.Add(image);
            stack.Children.Add(labelHost);

            var scale = new ScaleTransform(1, 1);
            var border = new Border
            {
                Tag = i,
                Width = CardWidth,
                Height = CardTotalHeight + 4,
                Background = Brushes.White,
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(2),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
                ClipToBounds = true,
                Child = stack
            };

            StripCanvas.Children.Add(border);
            _cards.Add(new CardVisual
            {
                Data = skin,
                Root = border,
                Scale = scale
            });
        }
    }

    private void UpdateStripLayout()
    {
        double stageW = Stage.ActualWidth > 0 ? Stage.ActualWidth : 858;
        double stageH = Stage.ActualHeight > 0 ? Stage.ActualHeight : 396;
        double centerX = stageW / 2.0;
        double topY = (stageH - (CardTotalHeight + 4)) / 2.0;

        for (int i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            double d = i - _position;
            double absD = Math.Abs(d);

            double left = centerX + d * CardSpacing - CardWidth / 2.0;
            Canvas.SetLeft(card.Root, left);
            Canvas.SetTop(card.Root, topY);

            double focus = Math.Clamp(1.0 - absD, 0.0, 1.0);
            double s = 0.90 + 0.10 * focus;
            card.Scale.ScaleX = s;
            card.Scale.ScaleY = s;
            card.Root.Opacity = 0.55 + 0.45 * focus;
            card.Root.BorderBrush = focus > 0.5 ? Brushes.Black : Brushes.Silver;
            Panel.SetZIndex(card.Root, 100 - (int)Math.Round(absD * 10));
        }
    }

    private int CenteredIndex => _cards.Count == 0 ? 0 : Math.Clamp((int)Math.Round(_position), 0, _cards.Count - 1);

    private void AnimateTo(int index)
    {
        if (_cards.Count == 0) return;
        _targetPosition = Math.Clamp(index, 0, _cards.Count - 1);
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
            UpdateStripLayout();
            StopAnimation();
            return;
        }
        _position += diff * 0.22;
        UpdateStripLayout();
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

    // ---- Input handling ----

    private void Stage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsOpen) UpdateStripLayout();
    }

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

        double raw = _dragStartPos - dx / CardSpacing;
        _position = Math.Clamp(raw, -0.35, _cards.Count - 1 + 0.35);
        UpdateStripLayout();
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

        // Plain click: find which card was clicked
        Point pt = e.GetPosition(Stage);
        var hit = VisualTreeHelper.HitTest(Stage, pt)?.VisualHit;
        for (var cur = hit; cur != null; cur = VisualTreeHelper.GetParent(cur))
        {
            if (cur is Border { Tag: int clicked })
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
                break;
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
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    private void Backdrop_MouseDown(object sender, MouseButtonEventArgs e) => Close();
    private void Panel_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private static ImageSource BuildRandomPortrait()
    {
        const double w = 308, h = 560;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Gainsboro, null, new RectangleGeometry(new Rect(0, 0, w, h))));

        var qText = new FormattedText("?", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI Semibold"), 140, Brushes.DimGray, 1);
        group.Children.Add(new GeometryDrawing(Brushes.DimGray, null,
            qText.BuildGeometry(new Point((w - qText.Width) / 2, (h - qText.Height) / 2))));

        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private static ImageSource BuildFallbackPortrait(ImageSource? icon)
    {
        const double w = 308, h = 560;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Gainsboro, null, new RectangleGeometry(new Rect(0, 0, w, h))));
        if (icon != null)
            group.Children.Add(new ImageDrawing(icon, new Rect((w - 160) / 2, (h - 160) / 2, 160, 160)));
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
