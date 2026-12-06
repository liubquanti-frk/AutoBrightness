namespace AutoBrightness;

sealed class SettingsForm : Form
{
    readonly Settings _s;
    readonly NumericUpDown _lMin, _lMax, _eMin, _eMax, _interval, _maxRad, _minChange, _lat, _lon;
    readonly CheckBox _manual;

    public SettingsForm(Settings s)
    {
        _s = s;
        Text = "AutoBrightness — налаштування";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        Font = new Font("Segoe UI", 9.5f);

        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(t);

        NumericUpDown Num(string label, decimal min, decimal max, decimal val, int dec = 0)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = dec, Width = 110,
                                        Increment = dec > 0 ? 0.01m : 1, Value = Math.Clamp(val, min, max) };
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 12, 3) });
            t.Controls.Add(n);
            return n;
        }

        _lMin = Num("Ноутбук: мінімум, %", 0, 100, s.LaptopMin);
        _lMax = Num("Ноутбук: максимум, %", 0, 100, s.LaptopMax);
        _eMin = Num("Монітор: мінімум, %", 0, 100, s.ExternalMin);
        _eMax = Num("Монітор: максимум, %", 0, 100, s.ExternalMax);
        _interval = Num("Оновлювати кожні, хв", 1, 120, s.IntervalMinutes);
        _maxRad = Num("«Максимум світла», Вт/м²", 50, 1200, (decimal)s.MaxRadiation);
        _minChange = Num("Мінімальна зміна, %", 0, 50, s.MinChange);

        _manual = new CheckBox { Text = "Задати координати вручну", AutoSize = true, Checked = s.ManualLocation,
                                 Margin = new Padding(3, 12, 3, 3) };
        t.Controls.Add(_manual);
        t.SetColumnSpan(_manual, 2);
        _lat = Num("Широта", -90, 90, (decimal)(s.Latitude ?? 0), 3);
        _lon = Num("Довгота", -180, 180, (decimal)(s.Longitude ?? 0), 3);
        _manual.CheckedChanged += (_, _) => _lat.Enabled = _lon.Enabled = _manual.Checked;
        _lat.Enabled = _lon.Enabled = _manual.Checked;

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true,
                                            Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Скасувати", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        t.Controls.Add(buttons);
        t.SetColumnSpan(buttons, 2);
        AcceptButton = ok;
        CancelButton = cancel;

        ok.Click += (_, _) => Save();
    }

    void Save()
    {
        _s.LaptopMin = (int)Math.Min(_lMin.Value, _lMax.Value);
        _s.LaptopMax = (int)Math.Max(_lMin.Value, _lMax.Value);
        _s.ExternalMin = (int)Math.Min(_eMin.Value, _eMax.Value);
        _s.ExternalMax = (int)Math.Max(_eMin.Value, _eMax.Value);
        _s.IntervalMinutes = (int)_interval.Value;
        _s.MaxRadiation = (double)_maxRad.Value;
        _s.MinChange = (int)_minChange.Value;
        _s.ManualLocation = _manual.Checked;
        if (_manual.Checked)
        {
            _s.Latitude = (double)_lat.Value;
            _s.Longitude = (double)_lon.Value;
        }
    }
}
