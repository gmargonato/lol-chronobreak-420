using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameLauncher;

/// <summary>What one position shows.</summary>
public sealed record SlotView(int Index, string Lane, string Name, ImageSource? Icon, bool IsYou)
{
    public IReadOnlyList<Choice> DChoices { get; init; } = [];
    public Choice? D { get; init; }
    public bool DEnabled { get; init; }
    public string? DTip { get; init; }
    public IReadOnlyList<Choice> FChoices { get; init; } = [];
    public Choice? F { get; init; }
    public bool FEnabled { get; init; }
    public string? FTip { get; init; }
    public IReadOnlyList<Choice> Skins { get; init; } = [];
    public Choice? Skin { get; init; }
    public bool SkinEnabled { get; init; }
    public bool HasChampion => Skin != null;
    public string RightClick { get; init; } = "";
    public string Label => $"{(Index < 5 ? "Blue" : "Red")} {Lane}: {Name}";
    public string Tip => (IsYou ? $"{Name} (you)" : $"{Name}. Click to play this seat.") + $"\nRight-click: {RightClick}.";
    private static readonly Brush InactiveCardBg = MakeFrozenGradient("#3D4147", "#2B2E33", "#1C1F24", "#14171B");
    private static readonly Brush ActiveCardBg = MakeFrozenGradient("#F7B442", "#EA8A1A", "#CF6910", "#9C4308");
    private static readonly Brush InactiveOutline = MakeFrozenGradient("#6C747E", "#4D545E", "#3B414A", "#2C3138");
    private static readonly Brush ActiveOutline = MakeFrozenGradient("#FFE2A6", "#F7A634", "#D97514", "#8A3C06");
    private static readonly Brush ActiveCaptionFg = Freeze(new SolidColorBrush(Colors.White));
    private static readonly Brush InactiveCaptionFg = Freeze(new SolidColorBrush(Color.FromRgb(0xE6, 0xE2, 0xD8)));

    public string Caption => IsYou ? $"{Lane} - YOU" : Lane;
    public FontWeight CaptionWeight => IsYou ? FontWeights.Bold : FontWeights.Normal;
    public Brush CardBackground => IsYou ? ActiveCardBg : InactiveCardBg;
    public Brush Outline => IsYou ? ActiveOutline : InactiveOutline;
    public Brush CaptionForeground => IsYou ? ActiveCaptionFg : InactiveCaptionFg;

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }
    private static Brush MakeFrozenGradient(string c0, string c1, string c2, string c3)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c0), 0.0));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c1), 0.42));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c2), 0.56));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c3), 1.0));
        g.Freeze();
        return g;
    }
}

public partial class MainWindow : Window
{
    private const int Jungle = 1;
    private const string NoChampion = "Your seat needs a champion.";
    private static readonly Brush IconBg = Freeze(new SolidColorBrush(Color.FromRgb(0x23, 0x2A, 0x34)));
    private static readonly Brush IconTextFg = Freeze(new SolidColorBrush(Color.FromRgb(0xE6, 0xA8, 0x3C)));
    private static readonly Brush DragTargetBg = Freeze(new SolidColorBrush(Color.FromRgb(0x5E, 0x3E, 0x14)));
    private static readonly Brush DragTargetBorder = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x78)));
    private static readonly Choice Random = new("random", "Random", TextIcon("?", 16, IconBg));
    private static readonly ImageSource NoneIcon = TextIcon("", 16, IconBg);

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }

    /// <summary>What is being pressed or dragged: a champion from the list, or a seat (Text is empty without a champion).</summary>
    private sealed record Drag(string Text, Champion? Champion = null, int Slot = -1);

    private readonly string? _root = FindRoot();
    private ChampionCatalog _catalog = null!;
    private GameInfoFile _file = null!;
    private GameProcess _game = null!;
    private LaneSpells _laneSpells = null!;
    private Drag? _drag;
    private Point _dragStart;
    private bool _dragging, _pending;
    private Border? _target;
    // The last problem shown by each repeating check, so that it is not shown again every time.
    private string? _readError, _watchError;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
        PreviewMouseLeftButtonDown += (_, e) => Press(e.OriginalSource as DependencyObject, e.GetPosition(this));
        PreviewMouseMove += (_, e) =>
        {
            if (_drag == null) return;
            if (e.LeftButton == MouseButtonState.Pressed) MoveTo(e.GetPosition(this));
            else EndDrag();
        };
        PreviewMouseLeftButtonUp += (_, e) => Release(e.GetPosition(this));
        PreviewMouseRightButtonUp += (_, e) => RightClick(e.OriginalSource as DependencyObject);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && ConfigEditor.IsOpen) { ConfigEditor.Close(); e.Handled = true; }
            else if (e.Key == Key.Escape && SkinPicker.IsOpen) { SkinPicker.Close(); e.Handled = true; }
            else if (e.Key == Key.Escape && _drag != null) { EndDrag(); e.Handled = true; }
        };
        LostMouseCapture += (_, _) => { if (_dragging) EndDrag(); };
        Closing += Window_Closing;
        Activated += (_, _) => PickUpOutsideChanges();
    }

    private string GameInfoPath => Path.Combine(_root!, "Settings", "GameInfo.json");

    private static string? FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "run.bat"))
                && File.Exists(Path.Combine(dir.FullName, "Settings", "GameInfo.json")))
                return dir.FullName;
        }
        return null;
    }

    private async Task LoadAsync()
    {
        if (_root == null)
        {
            Error("Could not find run.bat and Settings\\GameInfo.json. Keep the Launcher folder inside the game folder.");
            Close();
            return;
        }
        try
        {
            _catalog = await Task.Run(() => new ChampionCatalog(_root));
            _laneSpells = new LaneSpells(Path.Combine(_root, "Settings", "LauncherSpells.json"), _catalog.Spells.Select(s => s.Id));
            _file = GameInfoFile.Load(GameInfoPath);
            _game = new GameProcess(_root, ChampionCatalog.ClientLocation(_root));
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            Error($"Could not load the game data.\n\n{e.Message}");
            Close();
            return;
        }
        Main.IsEnabled = true;
        ShowChampions();
        ShowLineup();
        WatchGame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => WatchGame();
        timer.Start();
        SearchBox.Focus();
    }

    // ---- Display ----

    private void ShowLineup()
    {
        var views = _file.Slots.Select(ShowSlot).ToList();
        BlueSlots.ItemsSource = views.Take(5);
        RedSlots.ItemsSource = views.Skip(5);
        ShowPlayButton();
    }

    private void ShowPlayButton()
    {
        bool stopped = _game.State == GameState.Stopped;
        PlayButton.Content = _game.State switch { GameState.Running => "STOP", GameState.Starting => "STARTING...", _ => "PLAY" };
        PlayButton.IsEnabled = _game.State == GameState.Running || stopped && _file.HasHuman;
        PlayButton.ToolTip = stopped && !_file.HasHuman ? NoChampion : null;
        UpdateTargetBox(stopped);
    }

    private ServerTarget SelectedTarget => TargetBox?.SelectedIndex == 1 ? ServerTarget.Sandbox : ServerTarget.Main;
    private GameState? _lastTargetState;
    private bool _cachedHasSandbox;
    private string? _cachedMainInfo, _cachedSandboxInfo;
    private int? _cachedSandboxMap;

    private void UpdateTargetBox(bool stopped, bool refreshMetadata = false)
    {
        if (TargetBox == null) return;
        if (refreshMetadata || _lastTargetState != _game.State)
        {
            _lastTargetState = _game.State;
            _cachedHasSandbox = _game.HasSandboxBuild;
            _cachedMainInfo = _game.BuildInfo(ServerTarget.Main);
            _cachedSandboxInfo = _cachedHasSandbox ? _game.BuildInfo(ServerTarget.Sandbox) : null;
            _cachedSandboxMap = _game.SandboxMapOverride();
        }
        SandboxTargetItem.IsEnabled = _cachedHasSandbox;
        if (!_cachedHasSandbox && TargetBox.SelectedIndex == 1) TargetBox.SelectedIndex = 0;
        MainTargetItem.ToolTip = _cachedMainInfo ?? "Main server build";
        SandboxTargetItem.ToolTip = !_cachedHasSandbox
            ? "No Game-Sandbox server build found."
            : $"{_cachedSandboxInfo ?? "Sandbox server build"}{(_cachedSandboxMap is { } m ? $" — Map {m}" : "")}";
        TargetBox.IsEnabled = stopped;
        TargetBox.ToolTip = SelectedTarget == ServerTarget.Sandbox ? SandboxTargetItem.ToolTip : MainTargetItem.ToolTip;
    }

    private void Target_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_game != null) UpdateTargetBox(_game.State == GameState.Stopped, refreshMetadata: true);
    }

    private SlotView ShowSlot(Slot slot, int index)
    {
        bool you = index == _file.You;
        string lane = ChampionLanes.Names[index % 5];
        if (slot.Champion == null) return new SlotView(index, lane, "No champion", NoneIcon, you) { RightClick = "random champion" };

        // The champion in the file is only the last one rolled, so a random seat never shows it.
        var champion = slot.RandomChampion ? null : _catalog.Find(slot.Champion);
        var view = slot.RandomChampion
            ? new SlotView(index, lane, $"Random {lane} champion", Random.Icon, you) { RightClick = "no champion" }
            : new SlotView(index, lane, champion?.Name ?? slot.Champion, champion?.Icon, you) { RightClick = "remove" };

        IReadOnlyList<Choice> skins = [Random, .. champion?.Skins ?? []];
        bool random = slot.RandomChampion || (you ? _file.RandomSkin : slot.RandomSkin);
        int skinNumber = you ? _file.Skin : slot.Skin ?? 0;
        var (skinList, skin) = Pick(skins, random ? Random.Id : skinNumber.ToString(CultureInfo.InvariantCulture));

        // The server gives every bot Flash on D, and Smite on F to junglers.
        bool jungler = !you && index % 5 == Jungle;
        IReadOnlyList<Choice> fSpells = you || jungler ? _catalog.Spells
            : [Random, .. _catalog.Spells.Where(s => s.Id != "SummonerFlash")];
        var (dList, d) = Pick(_catalog.Spells, you ? _file.Spell1 : "SummonerFlash");
        var (fList, f) = Pick(fSpells, you ? _file.Spell2 : jungler ? "SummonerSmite" : slot.Spell ?? Random.Id);
        return view with
        {
            DChoices = dList, D = d, DEnabled = you, DTip = you ? d.Name : "Flash (bots always have it)",
            FChoices = fList, F = f, FEnabled = !jungler, FTip = jungler ? "Smite (bot junglers always have it)" : f.Name,
            Skins = skinList, Skin = skin, SkinEnabled = !slot.RandomChampion
        };
    }

    /// <summary>Finds a value, adding it to the list when it is one the launcher does not know.</summary>
    private static (IReadOnlyList<Choice>, Choice) Pick(IReadOnlyList<Choice> choices, string id)
    {
        var selected = choices.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (selected != null) return (choices, selected);
        selected = new Choice(id, id, null);
        return ([.. choices, selected], selected);
    }

    private static ImageSource TextIcon(string label, double size, Brush background)
    {
        var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), size, Brushes.Black, 1);
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(background, new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0x47, 0x56)), 1), new RectangleGeometry(new Rect(0, 0, 22, 22))));
        drawing.Children.Add(new GeometryDrawing(IconTextFg, null, text.BuildGeometry(new Point((22 - text.Width) / 2, (22 - text.Height) / 2))));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private void List_Changed(object sender, RoutedEventArgs e)
    {
        if (_catalog != null) ShowChampions();
    }

    private void ShowChampions()
    {
        string text = SearchBox.Text.Trim();
        var found = _catalog.Champions // Already alphabetical, and these sorts keep that order for ties.
            .Where(c => c.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || c.Id.Contains(text, StringComparison.OrdinalIgnoreCase));
        bool byLane = OrderBox.SelectedIndex == 0, byRole = OrderBox.SelectedIndex == 3;
        if (OrderBox.SelectedIndex == 2) found = found.OrderByDescending(c => c.Released, StringComparer.Ordinal);
        if (byRole) found = found.OrderBy(c => c.Role, StringComparer.Ordinal);
        if (byLane) found = found.OrderBy(c => ChampionLanes.Order(c.Lane));

        var view = new ListCollectionView(found.ToList());
        if (byRole) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Champion.Role)));
        if (byLane) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Champion.Lane)));
        ChampionList.ItemsSource = view;
        ChampionScroll.ScrollToTop();
    }

    // ---- Spells and skins ----

    private void Option_Changed(object sender, SelectionChangedEventArgs e)
    {
        var box = (ComboBox)sender;
        if (box.DataContext is not SlotView view || box.SelectedItem is not Choice choice) return;
        string option = (string)box.Tag;
        // Filling in the card also raises this event; only a different value is a change.
        if (choice == option switch { "D" => view.D, "F" => view.F, _ => view.Skin }) return;
        // The cards are rebuilt after a change, so let the box finish first.
        Dispatcher.BeginInvoke(() =>
        {
            SetOption(view.Index, option, choice.Id);
            if (view.Index == _file.You && option != "Skin") RememberSpells();
            Changed();
        });
    }

    private void SetOption(int index, string option, string id)
    {
        bool you = index == _file.You;
        var slot = _file.Slots[index];
        if (option == "Skin")
        {
            bool random = id == Random.Id;
            if (you) _file.RandomSkin = random; else slot.RandomSkin = random;
            if (random) return;
            int number = int.Parse(id, CultureInfo.InvariantCulture);
            if (you) _file.Skin = number; else slot.Skin = number;
        }
        else if (!you) slot.Spell = id == Random.Id ? null : id;
        // Picking the spell the other key already has swaps the two.
        else if (option == "D") (_file.Spell1, _file.Spell2) = (id, id == _file.Spell2 ? _file.Spell1 : _file.Spell2);
        else (_file.Spell1, _file.Spell2) = (id == _file.Spell1 ? _file.Spell2 : _file.Spell1, id);
    }

    /// <summary>Scrolling over a closed box would change it, and save, by accident.</summary>
    private void Option_Wheel(object sender, MouseWheelEventArgs e) => e.Handled = !((ComboBox)sender).IsDropDownOpen;

    private void Skin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SlotView view } || !view.SkinEnabled) return;
        var slot = _file.Slots[view.Index];
        if (slot.Champion == null || slot.RandomChampion) return;

        var champion = _catalog.Find(slot.Champion);
        string championId = champion?.Id ?? slot.Champion;
        string championName = champion?.Name ?? slot.Champion;
        string seatLabel = $"{(view.Index < 5 ? "Blue" : "Red")} {view.Lane}";

        var cards = view.Skins.Select(choice =>
        {
            bool isRandom = choice.Id == Random.Id;
            ImageSource? art = isRandom ? null : _catalog.LoadSkinArt(championId, choice.Id);
            return new SkinCard(choice.Id, choice.Name, art, isRandom);
        }).ToList();

        SkinPicker.Open(championName, seatLabel, cards, view.Skin?.Id ?? Random.Id, champion?.Icon, selectedSkinId =>
        {
            if (selectedSkinId == view.Skin?.Id) return;
            SetOption(view.Index, "Skin", selectedSkinId);
            Changed();
        });
    }

    // ---- Drag and drop ----

    private bool IsOverlayOpen => SkinPicker.IsOpen || ConfigEditor.IsOpen;

    private void Config_Click(object sender, RoutedEventArgs e)
    {
        if (!Main.IsEnabled) return;
        try
        {
            ConfigEditor.Open(GameInfoPath, Reload);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            Error($"Could not load GameInfo.json.\n\n{ex.Message}");
        }
    }

    private void Press(DependencyObject? source, Point position)
    {
        if (!Main.IsEnabled || IsOverlayOpen) return;
        if (FindParent<ComboBox>(source, _ => true) != null || FindParent<ButtonBase>(source, _ => true) != null) return;
        _dragStart = position;
        if (FindSlot(source) is { } slot)
        {
            int index = (int)slot.Tag;
            string? id = _file.Slots[index].Champion;
            _drag = new Drag(_file.Slots[index].RandomChampion ? Random.Name : _catalog.Find(id)?.Name ?? id ?? "", Slot: index);
        }
        else if (FindParent<StackPanel>(source, p => p.DataContext is Champion) is { DataContext: Champion champion } && champion.Enabled)
        {
            _drag = new Drag(champion.Name, champion);
        }
    }

    private void MoveTo(Point position)
    {
        if (_drag == null) return;
        if (!_dragging)
        {
            Vector moved = position - _dragStart;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (_drag.Text == "") return; // An empty seat can be clicked but not dragged.
            _dragging = true;
            GhostText.Text = _drag.Text;
            Ghost.Visibility = Visibility.Visible;
            CaptureMouse();
        }
        Canvas.SetLeft(Ghost, position.X + 12);
        Canvas.SetTop(Ghost, position.Y + 8);
        Highlight(SlotAt(position));
    }

    private void Release(Point position)
    {
        if (_drag is not { } drag) return;
        bool dragged = _dragging;
        int target = SlotAt(position) is { } border ? (int)border.Tag : -1;
        EndDrag();

        if (!dragged)
        {
            // A plain click on a seat makes it yours.
            if (drag.Champion != null || target != drag.Slot || target == _file.You) return;
            TakeSeat(target);
        }
        else if (drag.Champion == null && target == drag.Slot) return;
        else if (drag.Champion != null)
        {
            if (target < 0) return;
            _file.Assign(target, drag.Champion.Id);
        }
        else if (target >= 0) _file.Swap(drag.Slot, target);
        else _file.Clear(drag.Slot);
        Changed();
    }

    /// <summary>Makes a seat yours. A different lane brings the spells you last used there.</summary>
    private void TakeSeat(int index)
    {
        bool newLane = _file.You < 0 || index % 5 != _file.You % 5;
        _file.SetYou(index);
        if (newLane) (_file.Spell1, _file.Spell2) = _laneSpells[GameInfoFile.Lanes[index % 5]];
    }

    private void RememberSpells()
    {
        try
        {
            _laneSpells.Remember(GameInfoFile.Lanes[_file.You % 5], _file.Spell1, _file.Spell2);
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            Error($"Could not remember your spells for this lane.\n\n{e.Message}");
        }
    }

    private void RightClick(DependencyObject? source)
    {
        if (!Main.IsEnabled || IsOverlayOpen || _drag != null
            || FindParent<ComboBox>(source, _ => true) != null
            || FindParent<ButtonBase>(source, _ => true) != null
            || FindSlot(source) is not { } slot) return;
        ToggleSeat((int)slot.Tag);
    }

    /// <summary>Champion to none, then between none and random.</summary>
    private void ToggleSeat(int index)
    {
        if (_file.Slots[index].Champion == null) _file.SetRandom(index, RandomChampion(index));
        else _file.Clear(index);
        Changed();
    }

    /// <summary>A playable champion of the seat's lane that no other seat has.</summary>
    private string RandomChampion(int index)
    {
        var taken = _file.Slots.Where((_, i) => i != index).Select(s => s.Champion).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var free = _catalog.Champions.Where(c => c.Enabled && !taken.Contains(c.Id)).ToList();
        var fitting = free.Where(c => c.Lane == ChampionLanes.Names[index % 5]).ToList();
        if (fitting.Count > 0) free = fitting;
        return free[System.Random.Shared.Next(free.Count)].Id;
    }

    private void EndDrag()
    {
        _drag = null;
        _dragging = false;
        Ghost.Visibility = Visibility.Collapsed;
        Highlight(null);
        ReleaseMouseCapture();
    }

    private void Highlight(Border? slot)
    {
        if (_target == slot) return;
        if (_target != null)
        {
            _target.ClearValue(Border.BackgroundProperty);
            _target.ClearValue(Border.BorderBrushProperty);
        }
        if (slot != null)
        {
            slot.Background = DragTargetBg;
            slot.BorderBrush = DragTargetBorder;
        }
        _target = slot;
    }

    private Border? SlotAt(Point position) => FindSlot(InputHitTest(position) as DependencyObject);

    private static Border? FindSlot(DependencyObject? source) => FindParent<Border>(source, b => b.Tag is int);

    private static T? FindParent<T>(DependencyObject? source, Func<T, bool> match) where T : DependencyObject
    {
        for (; source != null; source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source))
            if (source is T found && match(found)) return found;
        return null;
    }

    // ---- Save and play ----

    /// <summary>Shows and saves a change. Without a human champion there is nothing valid to save yet.</summary>
    private void Changed()
    {
        _pending = true;
        ShowLineup();
        if (_file.HasHuman) Save();
    }

    private bool Save()
    {
        try
        {
            if (_file.ChangedOnDisk() && MessageBox.Show(this,
                    "GameInfo.json was changed outside the launcher.\n\nYes: load that version.\nNo: replace it with this lineup.",
                    "Launcher", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.No)
            {
                Reload();
                return false;
            }
            if (_file.Dropped.Count > 0 && MessageBox.Show(this,
                    "These entries do not fit the ten positions and will be removed from GameInfo.json:\n\n" + string.Join("\n", _file.Dropped),
                    "Launcher", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
            {
                Reload();
                return false;
            }
            _file.Save();
            Reload();
            return true;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            _pending = true;
            Error($"Could not save the lineup.\n\n{e.Message}");
            return false;
        }
    }

    private void Reload()
    {
        _file = GameInfoFile.Load(GameInfoPath);
        _pending = false;
        ShowLineup();
    }

    /// <summary>Shows edits made by hand in GameInfo.json when coming back to the window.</summary>
    private void PickUpOutsideChanges()
    {
        if (!Main.IsEnabled || _pending || _drag != null) return;
        try
        {
            if (_file.ChangedOnDisk()) Reload();
            _readError = null;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            // Closing the message activates the window, which comes back here.
            ErrorOnce(ref _readError, $"GameInfo.json could not be read.\n\n{e.Message}");
        }
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Look again first: the match may have started or ended since the last check.
            var shown = _game.State;
            _game.Refresh();
            if (_game.State != shown)
            {
                ShowGameState();
                return;
            }
            if (_game.State == GameState.Running) _game.Stop();
            else if (GameProcess.UdpPortOwner(GameProcess.ServerPort) != 0)
            {
                Error($"Another program is using the game's port ({GameProcess.ServerPort}).");
                return;
            }
            else
            {
                _file.RollChampions(RandomChampion);
                _file.RollSkins(champion => _catalog.Find(champion)?.Skins is { } skins
                    ? int.Parse(skins[System.Random.Shared.Next(skins.Count)].Id, CultureInfo.InvariantCulture)
                    : 0);
                if (!Save()) return;
                RememberSpells(); // Also covers spells edited by hand in GameInfo.json.
                _game.Start(SelectedTarget);
            }
            ShowGameState();
        }
        catch (Win32Exception ex)
        {
            Error($"Could not {(_game.State == GameState.Running ? "stop" : "start")} the game.\n\n{ex.Message}");
        }
    }

    private void WatchGame()
    {
        var before = _game.State;
        try
        {
            _game.Refresh();
            _watchError = null;
        }
        catch (Win32Exception ex)
        {
            ErrorOnce(ref _watchError, $"Could not close the game.\n\n{ex.Message}");
            return;
        }
        if (_game.State != before) ShowGameState();
    }

    private void ShowGameState()
    {
        ShowPlayButton();
        if (_game.State == GameState.Stopped && _game.StartError is { } error) Error(error);
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_pending || _file.HasHuman && Save()) return;
        e.Cancel = MessageBox.Show(this, $"Your last changes are not saved.{(_file.HasHuman ? "" : $" {NoChampion}")}\n\nClose anyway?",
            "Launcher", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK;
    }

    private static bool IsFileProblem(Exception e) => e is IOException or UnauthorizedAccessException or JsonException;

    /// <summary>Shows a problem unless it is the one already shown.</summary>
    private void ErrorOnce(ref string? shown, string message)
    {
        if (shown == message) return;
        shown = message; // Before the dialog: timers and events keep running while it is open.
        Error(message);
    }

    private void Error(string message) => MessageBox.Show(this, message, "Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
}
