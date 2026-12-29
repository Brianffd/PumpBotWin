namespace PumpBot;

/// <summary>[설정] 탭 맨 위의 설정 목록: 저장해 두고 클릭하면 적용</summary>
public partial class MainForm
{
    private GroupBox? _presetGroup;
    private PresetStore? _presets;
    private readonly ListBox _presetList = new() { Width = 320, Height = 130, IntegralHeight = false };
    private readonly TextBox _presetName = new() { Width = 220, PlaceholderText = "설정 이름" };

    // 화면에 칸이 없는 상승 돌파 설정도 함께 저장
    private static readonly string[] HiddenPresetProps =
    {
        "BreakoutEntry", "BreakoutPct", "BreakoutMaxChasePct", "BreakoutWindowSeconds", "BreakoutMaxHoldSeconds", "BreakoutSlots"
    };

    private void InitPresetPanel()
    {
        _presets = new PresetStore(Path.Combine(Path.GetDirectoryName(_cfgPath) ?? "", "presets.json"));
        if (_presets.LoadError != null) AddLog("[설정 목록 읽기 실패] " + _presets.LoadError);

        var save = new Button { Text = "현재 설정 저장", AutoSize = true };
        var delete = new Button { Text = "선택 삭제", AutoSize = true };
        save.Click += (_, _) => SavePreset();
        delete.Click += (_, _) => DeletePreset();
        _presetList.MouseClick += (_, e) =>
        {
            int i = _presetList.IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0) ApplyPreset((string)_presetList.Items[i]);
        };

        var right = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        right.Controls.AddRange(new Control[]
        {
            _presetName, save, delete,
            new Label { Text = "목록을 클릭하면 바로 적용됩니다.", AutoSize = true }
        });
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(8), WrapContents = false };
        row.Controls.Add(_presetList);
        row.Controls.Add(right);

        _presetGroup = new GroupBox { Text = "저장한 설정", AutoSize = true, MinimumSize = new Size(600, 0) };
        _presetGroup.Controls.Add(row);
        flowSettings.Controls.Add(_presetGroup);
        flowSettings.Controls.SetChildIndex(_presetGroup, 0);
        RefreshPresetList(null);
    }

    private void RefreshPresetList(string? select)
    {
        _presetList.Items.Clear();
        foreach (var name in _presets!.Items.Keys) _presetList.Items.Add(name);
        if (select != null) _presetList.SelectedItem = select;
    }

    private void SavePreset()
    {
        string name = _presetName.Text.Trim();
        if (name.Length == 0) { MessageBox.Show(this, "설정 이름을 입력하세요.", "설정 저장"); return; }
        if (_presets!.Items.ContainsKey(name) &&
            MessageBox.Show(this, $"'{name}' 설정을 덮어쓸까요?", "설정 저장", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try
        {
            ApplyUiToConfig();
            _presets.Put(name, _cfg, _nuds.Keys.Concat(_flags.Keys).Concat(_texts.Keys).Concat(HiddenPresetProps).Where(p => p != "LiveBreakout"));   // 실거래 켜짐은 저장 안 함
            SaveConfig(false);
            RefreshPresetList(name);
            AddLog($"설정 '{name}' 을(를) 목록에 저장했습니다.");
        }
        catch (Exception ex) { AddLog("설정 목록 저장 실패: " + ex.Message); }
    }

    private void ApplyPreset(string name)
    {
        if (_running) return;
        try
        {
            ApplyUiToConfig();             // 프리셋에 없는 항목은 지금 값을 유지
            _presets!.Apply(name, _cfg);
            LoadConfigToUi();
            ApplyUiToConfig();
            SaveConfig(false);
            ApplyDevFilterEnabled();
            ApplyRsiEnabled();
            _presetName.Text = name;
            AddLog($"설정 '{name}' 을(를) 적용했습니다.");
        }
        catch (Exception ex) { AddLog("설정 적용 실패: " + ex.Message); }
    }

    private void DeletePreset()
    {
        if (_presetList.SelectedItem is not string name) return;
        if (MessageBox.Show(this, $"'{name}' 설정을 삭제할까요?", "설정 삭제", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try { _presets!.Remove(name); RefreshPresetList(null); _presetName.Clear(); }
        catch (Exception ex) { AddLog("설정 삭제 실패: " + ex.Message); }
    }
}
