using BluetoothBatteryMonitor.Models;

namespace BluetoothBatteryMonitor.UI;

internal sealed class SettingsForm : Form
{
    private readonly NumericUpDown _measurement = new()
    {
        Minimum = 1,
        Maximum = 3600,
        Width = 100
    };

    private readonly NumericUpDown _history = new()
    {
        Minimum = 1,
        Maximum = 3600,
        Width = 100
    };

    private readonly NumericUpDown _retention = new()
    {
        Minimum = 1,
        Maximum = 365,
        Width = 100
    };

    private readonly NumericUpDown _minimumEstimate = new()
    {
        Minimum = 1,
        Maximum = 1440,
        Width = 100
    };

    internal int MeasurementIntervalSeconds =>
        (int)_measurement.Value;

    internal int HistoryIntervalSeconds =>
        (int)_history.Value;

    internal int HistoryRetentionDays =>
        (int)_retention.Value;

    internal int MinimumEstimateMinutes =>
        (int)_minimumEstimate.Value;

    internal SettingsForm(AppSettings settings)
    {
        Text = "監視設定";
        ClientSize = new Size(430, 270);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;

        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        _measurement.Value = Math.Clamp(
            settings.MeasurementIntervalSeconds, 1, 3600);

        _history.Value = Math.Clamp(
            settings.HistoryIntervalSeconds, 1, 3600);

        _retention.Value = Math.Clamp(
            settings.HistoryRetentionDays, 1, 365);

        _minimumEstimate.Value = Math.Clamp(
            settings.MinimumEstimateMinutes, 1, 1440);

        AddRow("測定間隔", _measurement, "秒", 20);
        AddRow("履歴記録間隔", _history, "秒", 60);
        AddRow("履歴保存期間", _retention, "日", 100);
        AddRow("推定の最低計測時間", _minimumEstimate, "分", 140);

        var resetButton = new Button
        {
            Text = "初期値に戻す",
            Location = new Point(20, 220),
            Size = new Size(115, 30)
        };

        resetButton.Click += (_, _) =>
        {
            _measurement.Value = 30;
            _history.Value = 60;
            _retention.Value = 30;
            _minimumEstimate.Value = 10;
        };

        var okButton = new Button
        {
            Text = "OK",
            Location = new Point(250, 220),
            Size = new Size(70, 30)
        };

        okButton.Click += (_, _) =>
        {
            if (_history.Value < _measurement.Value)
            {
                MessageBox.Show(
                    this,
                    "履歴記録間隔は測定間隔以上にしてください。",
                    Text,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        var cancelButton = new Button
        {
            Text = "キャンセル",
            Location = new Point(325, 220),
            Size = new Size(85, 30),
            DialogResult = DialogResult.Cancel
        };

        Controls.AddRange(new Control[]
        {
            resetButton,
            okButton,
            cancelButton
        });

        AcceptButton = okButton;
        CancelButton = cancelButton;
    }

    private void AddRow(
        string title,
        NumericUpDown input,
        string unit,
        int y)
    {
        Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            Location = new Point(20, y + 4)
        });

        input.Location = new Point(220, y);
        Controls.Add(input);

        Controls.Add(new Label
        {
            Text = unit,
            AutoSize = true,
            Location = new Point(330, y + 4)
        });
    }
}
