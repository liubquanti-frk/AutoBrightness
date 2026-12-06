using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace AutoBrightness;

sealed class TrayApp : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AppName = "AutoBrightness";

    readonly Settings _s = Settings.Load();
    readonly NotifyIcon _icon;
    readonly System.Windows.Forms.Timer _timer = new();
    readonly ToolStripMenuItem _status = new("Запуск…") { Enabled = false };
    readonly ToolStripMenuItem _enabled = new("Автоматично") { CheckOnClick = true };
    readonly ToolStripMenuItem _autostart = new("Запускати з Windows") { CheckOnClick = true };
    readonly ToolStripMenuItem _offsetMenu = new("Поправка");

    LightReading? _last;
    int? _appliedLaptop, _appliedExternal;
    DateTime _locationTime = DateTime.MinValue;
    bool _busy, _warnedLocation;

    public TrayApp()
    {
        _enabled.Checked = _s.Enabled;
        _enabled.CheckedChanged += (_, _) => { _s.Enabled = _enabled.Checked; _s.Save(); if (_s.Enabled) Apply(force: true); UpdateStatus(); };

        _autostart.Checked = IsAutostart();
        _autostart.CheckedChanged += (_, _) => SetAutostart(_autostart.Checked);

        foreach (int o in new[] { 30, 20, 10, 0, -10, -20, -30 })
        {
            var item = new ToolStripMenuItem(o == 0 ? "Без поправки" : $"{o:+0;-0} %") { Tag = o };
            item.Click += (_, _) => { _s.Offset = (int)item.Tag!; _s.Save(); SyncOffsetChecks(); Apply(force: true); };
            _offsetMenu.DropDownItems.Add(item);
        }
        SyncOffsetChecks();

        var menu = new ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_enabled);
        menu.Items.Add("Оновити зараз", null, async (_, _) => await RefreshAsync(force: true));
        menu.Items.Add(_offsetMenu);
        menu.Items.Add("Налаштування…", null, (_, _) => OpenSettings());
        menu.Items.Add(_autostart);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Вихід", null, (_, _) => ExitThread());

        _icon = new NotifyIcon { Icon = MakeIcon(), Text = AppName, ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowStatusBalloon(); };

        _timer.Interval = Math.Max(1, _s.IntervalMinutes) * 60_000;
        _timer.Tick += async (_, _) => await RefreshAsync(force: false);
        _timer.Start();

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        _ = RefreshAsync(force: true);
    }

    // ---------- основна логіка ----------

    async Task RefreshAsync(bool force)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await EnsureLocationAsync();
            if (_s.Latitude is not double lat || _s.Longitude is not double lon)
            {
                _status.Text = "Немає розташування";
                _icon.Text = $"{AppName}: немає розташування";
                if (!_warnedLocation)
                {
                    _warnedLocation = true;
                    _icon.ShowBalloonTip(5000, AppName,
                        "Не вдалося визначити розташування. Увімкніть службу розташування Windows або задайте координати в налаштуваннях.",
                        ToolTipIcon.Warning);
                }
                return;
            }
            _last = await LightService.GetAsync(lat, lon);
            Apply(force);
        }
        finally { _busy = false; }
    }

    async Task EnsureLocationAsync()
    {
        if (_s.ManualLocation) return;
        if (_s.Latitude != null && DateTime.Now - _locationTime < TimeSpan.FromHours(6)) return;

        var loc = await LocationService.GetAsync();
        if (loc is { } l)
        {
            _s.Latitude = Math.Round(l.lat, 3);
            _s.Longitude = Math.Round(l.lon, 3);
            _s.Save();
            _locationTime = DateTime.Now;
        }
        // інакше лишаються збережені раніше координати
    }

    (int laptop, int external) Targets()
    {
        double level = LightService.ToLevel(_last?.Radiation ?? 0, _s.MaxRadiation);
        int L(int min, int max) => Math.Clamp((int)Math.Round(min + level * (max - min)) + _s.Offset, 0, 100);
        return (L(_s.LaptopMin, _s.LaptopMax), L(_s.ExternalMin, _s.ExternalMax));
    }

    async void Apply(bool force)
    {
        if (_last == null) return;
        var (laptop, external) = Targets();

        if (_s.Enabled)
        {
            bool doLaptop = force || _appliedLaptop is not int pl || Math.Abs(pl - laptop) >= _s.MinChange;
            bool doExternal = force || _appliedExternal is not int pe || Math.Abs(pe - external) >= _s.MinChange;

            // DDC/CI повільний — виконуємо поза UI-потоком
            await Task.Run(() =>
            {
                if (doLaptop) LaptopBrightness.TrySet(laptop);
                if (doExternal) ExternalBrightness.TrySet(external);
            });
            if (doLaptop) _appliedLaptop = laptop;
            if (doExternal) _appliedExternal = external;
        }
        UpdateStatus();
    }

    void UpdateStatus()
    {
        if (_last == null) return;
        var (laptop, external) = Targets();
        string src = _last.FromWeather ? "" : " (оцінка, офлайн)";
        string state = _s.Enabled ? "" : " — вимкнено";
        _status.Text = $"Світло: {_last.Radiation:0} Вт/м²{src} → ноутбук {laptop}%, монітор {external}%{state}";
        string tip = $"{AppName}: {_last.Radiation:0} Вт/м², {laptop}% / {external}%";
        _icon.Text = tip.Length > 127 ? tip[..127] : tip;
    }

    void ShowStatusBalloon() =>
        _icon.ShowBalloonTip(4000, AppName, _status.Text ?? "", ToolTipIcon.Info);

    // ---------- події системи ----------

    async void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        await Task.Delay(5000); // дати мережі й моніторам прокинутись
        _appliedLaptop = _appliedExternal = null;
        await RefreshAsync(force: true);
    }

    async void OnDisplayChanged(object? sender, EventArgs e)
    {
        await Task.Delay(3000); // новий монітор не одразу відповідає по DDC/CI
        _appliedExternal = null;
        Apply(force: false);
    }

    // ---------- меню ----------

    void SyncOffsetChecks()
    {
        foreach (ToolStripMenuItem i in _offsetMenu.DropDownItems)
            i.Checked = (int)i.Tag! == _s.Offset;
        _offsetMenu.Text = _s.Offset == 0 ? "Поправка" : $"Поправка ({_s.Offset:+0;-0} %)";
    }

    void OpenSettings()
    {
        using var f = new SettingsForm(_s);
        if (f.ShowDialog() != DialogResult.OK) return;
        _s.Save();
        _timer.Interval = Math.Max(1, _s.IntervalMinutes) * 60_000;
        _locationTime = DateTime.MinValue;
        _ = RefreshAsync(force: true);
    }

    static bool IsAutostart()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(AppName) != null;
    }

    static void SetAutostart(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(AppName, $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue(AppName, false);
    }

    static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Color.FromArgb(255, 196, 0), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                g.DrawLine(pen, 16 + (float)(Math.Cos(a) * 10), 16 + (float)(Math.Sin(a) * 10),
                                16 + (float)(Math.Cos(a) * 14), 16 + (float)(Math.Sin(a) * 14));
            }
            using var b = new SolidBrush(Color.FromArgb(255, 196, 0));
            g.FillEllipse(b, 9, 9, 14, 14);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _timer.Stop();
        _icon.Visible = false;
        _icon.Dispose();
        base.ExitThreadCore();
    }
}
