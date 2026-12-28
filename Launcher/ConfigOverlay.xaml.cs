using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GameLauncher;

public partial class ConfigOverlay : UserControl
{
    private GameConfigFile? _config;
    private Action? _onSaved;

    public bool IsOpen => Visibility == Visibility.Visible;

    public ConfigOverlay()
    {
        InitializeComponent();
        PreviewKeyDown += Overlay_KeyDown;
    }

    public void Open(string gameInfoPath, Action onSaved)
    {
        _config = GameConfigFile.Load(gameInfoPath);
        _onSaved = onSaved;
        ErrorText.Visibility = Visibility.Collapsed;
        ErrorText.Text = "";

        Populate(_config.Values);
        TabGame.IsChecked = true;
        UpdateTabs();
        Visibility = Visibility.Visible;
        Focus();
    }

    public void Close()
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        _config = null;
        _onSaved = null;
    }

    private void Populate(GameConfigValues v)
    {
        // Game Rules
        CheatsBox.IsChecked = v.CheatsEnabled;
        ManaCostsBox.IsChecked = v.ManaCostsEnabled;
        CooldownsBox.IsChecked = v.CooldownsEnabled;
        MinionSpawnsBox.IsChecked = v.MinionSpawnsEnabled;
        LogInPacketsBox.IsChecked = v.LogInPackets;
        LogOutPacketsBox.IsChecked = v.LogOutPackets;
        TickRateBox.Text = FormatInt(v.TickRate);
        ForceStartBox.Text = FormatInt(v.ForceStartTimer);

        // Match Pacing
        FirstMinionsBox.Text = FormatOptDouble(v.FirstMinionsSeconds);
        FirstBuffsBox.Text = FormatOptDouble(v.FirstBuffsSeconds);
        FirstSmallCampsBox.Text = FormatOptDouble(v.FirstSmallCampsSeconds);
        FirstDragonBox.Text = FormatOptDouble(v.FirstDragonSeconds);
        FirstBaronBox.Text = FormatOptDouble(v.FirstBaronSeconds);
        PassiveGoldStartBox.Text = FormatOptDouble(v.PassiveGoldStartSeconds);
        GoldBonusBox.Text = FormatDouble(v.GoldBonusPercent);
        XpBonusBox.Text = FormatDouble(v.XpBonusPercent);
        XpSharedBox.Text = FormatDouble(v.XpSharedMinionPercent);

        // AI Buffs
        AiEnabledBox.IsChecked = v.AiBuffsEnabled;
        DmgDealtBox.Text = FormatDouble(v.DamageDealtPercent);
        DmgTakenBox.Text = FormatDouble(v.DamageTakenPercent);
        JungleDmgDealtBox.Text = FormatDouble(v.JungleDamageDealtPercent);
        JungleDmgTakenBox.Text = FormatDouble(v.JungleDamageTakenPercent);
        RespawnTimeBox.Text = FormatDouble(v.RespawnTimePercent);
        HpRegenBox.Text = FormatDouble(v.HealthRegenPercent);
        MpRegenBox.Text = FormatDouble(v.ManaRegenPercent);
        CdrBox.Text = FormatDouble(v.CooldownReductionPercent);
        GoldPer10Box.Text = FormatDouble(v.GoldPer10Seconds);
        AiXpBox.Text = FormatDouble(v.ExperiencePercent);

        UpdateAiEnabled();
    }

    private bool TryApplyInputs(GameConfigValues v, out string? error)
    {
        error = null;

        // Game Rules
        if (!TryParseInt(TickRateBox, "Tick rate", 1, 240, out int tickRate, ref error)
            || !TryParseInt(ForceStartBox, "Force start timer", 0, 3600, out int forceStart, ref error))
        {
            TabGame.IsChecked = true;
            return false;
        }

        // Match Pacing
        if (!TryParseOptDouble(FirstMinionsBox, "First minions", 0, 3600, out double? minions, ref error)
            || !TryParseOptDouble(FirstBuffsBox, "First buff camps", 0, 3600, out double? buffs, ref error)
            || !TryParseOptDouble(FirstSmallCampsBox, "First small camps", 0, 3600, out double? camps, ref error)
            || !TryParseOptDouble(FirstDragonBox, "First dragon", 0, 3600, out double? dragon, ref error)
            || !TryParseOptDouble(FirstBaronBox, "First baron", 0, 7200, out double? baron, ref error)
            || !TryParseOptDouble(PassiveGoldStartBox, "Passive gold start", 0, 3600, out double? passiveGold, ref error)
            || !TryParseDouble(GoldBonusBox, "Gold bonus", -99, 1000, out double goldBonus, ref error)
            || !TryParseDouble(XpBonusBox, "XP bonus", -99, 1000, out double xpBonus, ref error)
            || !TryParseDouble(XpSharedBox, "Shared minion XP", 0, 500, out double xpShared, ref error))
        {
            TabPacing.IsChecked = true;
            return false;
        }

        // AI Buffs
        if (!TryParseDouble(DmgDealtBox, "Damage dealt", -99, 1000, out double dmgDealt, ref error)
            || !TryParseDouble(DmgTakenBox, "Damage taken", -99, 1000, out double dmgTaken, ref error)
            || !TryParseDouble(JungleDmgDealtBox, "Jungle damage dealt", -99, 1000, out double jDmgDealt, ref error)
            || !TryParseDouble(JungleDmgTakenBox, "Jungle damage taken", -99, 1000, out double jDmgTaken, ref error)
            || !TryParseDouble(RespawnTimeBox, "Respawn time", -99, 1000, out double respawn, ref error)
            || !TryParseDouble(HpRegenBox, "Health regen", -99, 1000, out double hpRegen, ref error)
            || !TryParseDouble(MpRegenBox, "Mana regen", -99, 1000, out double mpRegen, ref error)
            || !TryParseDouble(CdrBox, "Cooldown reduction", -100, 100, out double cdr, ref error)
            || !TryParseDouble(GoldPer10Box, "Bonus gold", -100, 1000, out double goldPer10, ref error)
            || !TryParseDouble(AiXpBox, "Bonus XP", -99, 1000, out double aiXp, ref error))
        {
            TabAi.IsChecked = true;
            return false;
        }

        v.CheatsEnabled = CheatsBox.IsChecked == true;
        v.ManaCostsEnabled = ManaCostsBox.IsChecked == true;
        v.CooldownsEnabled = CooldownsBox.IsChecked == true;
        v.MinionSpawnsEnabled = MinionSpawnsBox.IsChecked == true;
        v.LogInPackets = LogInPacketsBox.IsChecked == true;
        v.LogOutPackets = LogOutPacketsBox.IsChecked == true;
        v.TickRate = tickRate;
        v.ForceStartTimer = forceStart;

        v.FirstMinionsSeconds = minions;
        v.FirstBuffsSeconds = buffs;
        v.FirstSmallCampsSeconds = camps;
        v.FirstDragonSeconds = dragon;
        v.FirstBaronSeconds = baron;
        v.PassiveGoldStartSeconds = passiveGold;
        v.GoldBonusPercent = goldBonus;
        v.XpBonusPercent = xpBonus;
        v.XpSharedMinionPercent = xpShared;

        v.AiBuffsEnabled = AiEnabledBox.IsChecked == true;
        v.DamageDealtPercent = dmgDealt;
        v.DamageTakenPercent = dmgTaken;
        v.JungleDamageDealtPercent = jDmgDealt;
        v.JungleDamageTakenPercent = jDmgTaken;
        v.RespawnTimePercent = respawn;
        v.HealthRegenPercent = hpRegen;
        v.ManaRegenPercent = mpRegen;
        v.CooldownReductionPercent = cdr;
        v.GoldPer10Seconds = goldPer10;
        v.ExperiencePercent = aiXp;

        return true;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_config == null) return;

        if (!TryApplyInputs(_config.Values, out string? error))
        {
            ShowError(error!);
            return;
        }

        try
        {
            if (_config.ChangedOnDisk() && MessageBox.Show(
                    Window.GetWindow(this),
                    "GameInfo.json was changed outside the launcher.\n\nYes: discard your edits and close.\nNo: overwrite with these settings.",
                    "Launcher", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.No)
            {
                var callback = _onSaved;
                Close();
                callback?.Invoke();
                return;
            }

            _config.Save();
            var onSaved = _onSaved;
            Close();
            onSaved?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ShowError($"Could not save config: {ex.Message}");
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void Tab_Changed(object sender, RoutedEventArgs e)
    {
        if (GamePanel != null) UpdateTabs();
    }

    private void UpdateTabs()
    {
        GamePanel.Visibility = TabGame.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PacingPanel.Visibility = TabPacing.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AiPanel.Visibility = TabAi.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AiEnabled_Changed(object sender, RoutedEventArgs e) => UpdateAiEnabled();

    private void UpdateAiEnabled()
    {
        if (AiFieldsGrid == null) return;
        bool on = AiEnabledBox.IsChecked == true;
        AiFieldsGrid.IsEnabled = on;
        AiFieldsGrid.Opacity = on ? 1.0 : 0.45;
    }

    private void Overlay_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsOpen)
        {
            Close();
            e.Handled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    private void Backdrop_MouseDown(object sender, MouseButtonEventArgs e) => Close();
    private void Panel_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private static string FormatInt(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string FormatDouble(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    private static string FormatOptDouble(double? value) => value.HasValue ? FormatDouble(value.Value) : "";

    private static bool TryParseInt(TextBox box, string label, int min, int max, out int value, ref string? error)
    {
        string raw = box.Text.Trim();
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value < min || value > max)
        {
            error = $"{label} must be a whole number between {min} and {max}.";
            box.Focus();
            box.SelectAll();
            return false;
        }
        return true;
    }

    private static bool TryParseDouble(TextBox box, string label, double min, double max, out double value, ref string? error)
    {
        string raw = box.Text.Trim();
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || value < min || value > max)
        {
            error = $"{label} must be a number between {min} and {max}.";
            box.Focus();
            box.SelectAll();
            return false;
        }
        return true;
    }

    private static bool TryParseOptDouble(TextBox box, string label, double min, double max, out double? value, ref string? error)
    {
        string raw = box.Text.Trim();
        if (raw.Length == 0)
        {
            value = null;
            return true;
        }
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) || parsed < min || parsed > max)
        {
            value = null;
            error = $"{label} must be blank or a number between {min} and {max}.";
            box.Focus();
            box.SelectAll();
            return false;
        }
        value = parsed;
        return true;
    }
}
