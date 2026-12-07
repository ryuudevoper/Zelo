using System.Windows;
using System.Windows.Controls;
using Zelo.Core;

namespace Zelo.Pages;

public partial class AboutPage : UserControl
{
    public AboutPage()
    {
        InitializeComponent();
        Header.Subtitle = $"Preferências do app, privacidade e informações. Versão {Ui.Version}, Windows 10 e 11 (64 bits).";
        ShowAnim();
        Loaded += async (_, _) => await ShowMaintenance();
        TraySwitch.IsChecked = AppSettings.Current.TrayIcon;
        CloseTraySwitch.IsChecked = AppSettings.Current.CloseToTray;
        _langLoading = true;
        LangBox.ItemsSource = Loc.Choices.Select(c => c.Name).ToList();
        LangBox.SelectedIndex = Math.Max(0, Array.FindIndex(Loc.Choices, c => c.Code == AppSettings.Current.Language));
        _langLoading = false;
    }

    bool _langLoading;

    void Lang_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_langLoading || LangBox.SelectedIndex < 0) return;
        AppSettings.Current.Language = Loc.Choices[LangBox.SelectedIndex].Code;
        AppSettings.Current.Save();
        LangNote.Text = "Vale ao abrir o Zelo de novo.";
    }

    void Tray_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.TrayIcon = TraySwitch.IsChecked == true;
        AppSettings.Current.Save();
        if (!AppSettings.Current.TrayIcon) Tray.Remove();
        else if (Window.GetWindow(this) is { } w) Tray.Init(w);
    }

    void CloseTray_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.CloseToTray = CloseTraySwitch.IsChecked == true;
        AppSettings.Current.Save();
    }

    // ---------- Atualizações ----------

    void UpdSwitch_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.AutoUpdateCheck = UpdSwitch.IsChecked == true;
        AppSettings.Current.Save();
    }

    async void UpdCheck_Click(object sender, RoutedEventArgs e) => await CheckUpdates(this);

    /// <summary>Procura e, se o usuário aceitar, atualiza. Usado pelo botão e pela verificação ao abrir.</summary>
    public static async Task CheckUpdates(AboutPage? page)
    {
        if (page != null) { page.UpdBtn.IsEnabled = false; page.UpdStatus.Text = "Consultando…"; }
        var (info, msg) = await Zelo.Services.Updater.Check();
        if (page != null) { page.UpdBtn.IsEnabled = true; page.UpdStatus.Text = msg; }
        if (info == null) return;
        var notes = info.Notes.Length > 600 ? info.Notes[..600] + "…" : info.Notes;
        if (!Ui.Confirm($"A versão {info.Tag} do Zelo está disponível (você usa a {Ui.Version}).\n\n{notes}\n\nAtualizar agora? O Zelo vai fechar e abrir de novo.", "Atualização")) return;
        try
        {
            await Zelo.Services.Updater.Apply(info, new Progress<string>(s => { if (page != null) page.UpdStatus.Text = s; }));
            Application.Current.Shutdown();
        }
        catch (Exception ex) { Ui.Error("A atualização não foi feita.", ex); }
    }

    // ---------- Manutenção agendada ----------

    async Task ShowMaintenance()
    {
        DayButtons.Children.Clear();
        foreach (var (code, name) in Zelo.Services.Maintenance.Days)
        {
            var b = new Button { Content = name, Tag = code, MinHeight = 30, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6) };
            b.Style = (Style)FindResource(code == AppSettings.Current.MaintenanceDay ? "Primary" : typeof(Button));
            b.Click += async (_, _) => { AppSettings.Current.MaintenanceDay = code; AppSettings.Current.Save(); await Reschedule(); };
            DayButtons.Children.Add(b);
        }
        MaintTime.Text = AppSettings.Current.MaintenanceTime;
        UpdSwitch.IsChecked = AppSettings.Current.AutoUpdateCheck;
        if (Zelo.Services.Updater.ManagedBy is string hub)
        {
            // Instalado pelo Nyxz Hub: as atualizações chegam por lá; o Zelo não troca os próprios arquivos.
            UpdSwitch.IsEnabled = false;
            UpdSwitch.IsChecked = false;
            UpdBtn.IsEnabled = false;
            UpdStatus.Text = $"Atualizado pelo {hub}.";
        }
        MaintSwitch.IsChecked = await Zelo.Services.Maintenance.IsScheduled();
        var last = Zelo.Services.Maintenance.History().LastOrDefault();
        MaintLast.Text = last == null ? "Ainda não rodou." : "Última: " + last.Summary;
    }

    async Task Reschedule()
    {
        if (MaintSwitch.IsChecked == true)
        {
            var err = await Zelo.Services.Maintenance.Schedule(AppSettings.Current.MaintenanceDay, AppSettings.Current.MaintenanceTime);
            if (err != null) { Ui.Info(err); MaintSwitch.IsChecked = false; }
        }
        await ShowMaintenance();
    }

    async void Maint_Click(object sender, RoutedEventArgs e)
    {
        if (MaintSwitch.IsChecked == true) await Reschedule();
        else { await Zelo.Services.Maintenance.Unschedule(); await ShowMaintenance(); }
    }

    async void MaintTime_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!TimeSpan.TryParse(MaintTime.Text, out var t) || t.TotalHours >= 24) { MaintTime.Text = AppSettings.Current.MaintenanceTime; return; }
        AppSettings.Current.MaintenanceTime = t.ToString(@"hh\:mm");
        AppSettings.Current.Save();
        await Reschedule();
    }

    void MaintNow_Click(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, Zelo.Services.Maintenance.Arg) { UseShellExecute = true }); }
        catch (Exception ex) { Ui.Error("Não foi possível iniciar a manutenção.", ex); }
    }

    void ShowAnim()
    {
        AnimSwitch.IsChecked = AppSettings.Animate;
        IntroSwitch.IsChecked = AppSettings.Current.AlwaysFullIntro;
        IntroSwitch.IsEnabled = AppSettings.Animate;
        AnimNote.Text = AppSettings.Current.Animations is null
            ? $"Seguindo a opção \"Efeitos de animação\" do Windows (agora {(SystemParameters.ClientAreaAnimation ? "ligada" : "desligada")})."
            : "Escolhido por você. Vale na hora, inclusive na tela de abertura.";
    }

    void Anim_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.Animations = AnimSwitch.IsChecked == true;
        AppSettings.Current.Save();
        ShowAnim();
    }

    void Intro_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.AlwaysFullIntro = IntroSwitch.IsChecked == true;
        AppSettings.Current.Save();
    }

    void AnimDefault_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.Animations = null;
        AppSettings.Current.Save();
        ShowAnim();
    }

    void Data_Click(object sender, RoutedEventArgs e) => Sys.Open(Paths.Data);

    void Log_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(Log.FilePath)) Log.Write("Registro criado.");
        Sys.Open(Log.FilePath);
    }

    void Link_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string url }) Sys.Open(url);
    }
}
