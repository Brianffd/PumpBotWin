using System.Security.Cryptography;

namespace PumpBot;

/// <summary>[설정] 탭의 개인키 암호화 저장·불러오기</summary>
public partial class MainForm
{
    private static string KeyFile => Path.Combine(AppContext.BaseDirectory, "wallet.key");

    private void InitKeyPanel()
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(8), WrapContents = false };
        var save = new Button { Text = "키 암호화 저장", AutoSize = true };
        var load = new Button { Text = "저장한 키 불러오기", AutoSize = true };
        var delete = new Button { Text = "저장한 키 삭제", AutoSize = true };
        save.Click += (_, _) => SaveKey();
        load.Click += (_, _) => LoadKey();
        delete.Click += (_, _) => DeleteKey();
        row.Controls.AddRange(new Control[] { save, load, delete });

        var group = new GroupBox { Text = "개인키 보관 (비밀번호 암호화)", AutoSize = true, MinimumSize = new Size(600, 0) };
        group.Controls.Add(row);
        flowSettings.Controls.Add(group);
        flowSettings.Controls.SetChildIndex(group, 1);
    }

    private void SaveKey()
    {
        if (_running) return;
        string key = txtKey.Text.Trim();
        if (key.Length == 0) { MessageBox.Show(this, "개인키 칸에 키를 먼저 입력하세요.", "키 저장"); return; }
        try
        {
            using (LiveTrader.Create(key, txtRpc.Text, _cfg)) { }          // 키 형식 확인
            if (File.Exists(KeyFile) && MessageBox.Show(this, "저장해 둔 키를 덮어쓸까요?", "키 저장", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (AskPassword("저장할 비밀번호 (8자 이상)") is not { } first) return;
            if (first.Length < 8) { MessageBox.Show(this, "비밀번호는 8자 이상이어야 합니다.", "키 저장"); return; }
            if (AskPassword("비밀번호를 한 번 더 입력") is not { } second) return;
            if (first != second) { MessageBox.Show(this, "두 비밀번호가 다릅니다.", "키 저장"); return; }
            KeyVault.Save(KeyFile, key, first);
            AddLog("개인키를 암호화해서 저장했습니다 (wallet.key).");
        }
        catch (Exception ex) { MessageBox.Show(this, "저장하지 못했습니다: " + ex.Message, "키 저장"); }
    }

    private void LoadKey()
    {
        if (_running) return;
        if (!File.Exists(KeyFile)) { MessageBox.Show(this, "저장해 둔 키가 없습니다.", "키 불러오기"); return; }
        if (AskPassword("비밀번호") is not { } password) return;
        try
        {
            txtKey.Text = KeyVault.Load(KeyFile, password);
            AddLog("저장한 개인키를 불러왔습니다.");
            _ = RefreshWalletAsync();
        }
        catch (CryptographicException) { MessageBox.Show(this, "비밀번호가 틀렸거나 파일이 손상됐습니다.", "키 불러오기"); }
        catch (Exception ex) { MessageBox.Show(this, "불러오지 못했습니다: " + ex.Message, "키 불러오기"); }
    }

    private void DeleteKey()
    {
        if (_running || !File.Exists(KeyFile)) return;
        if (MessageBox.Show(this, "저장해 둔 키 파일을 삭제할까요?", "키 삭제", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try { File.Delete(KeyFile); AddLog("저장한 개인키 파일을 삭제했습니다."); }
        catch (Exception ex) { AddLog("키 파일 삭제 실패: " + ex.Message); }
    }

    private string? AskPassword(string title)
    {
        using var form = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        var box = new TextBox { UseSystemPasswordChar = true, Width = 280 };
        var ok = new Button { Text = "확인", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel, AutoSize = true };
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12) };
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange(new Control[] { ok, cancel });
        panel.Controls.AddRange(new Control[] { box, buttons });
        form.Controls.Add(panel);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog(this) == DialogResult.OK && box.Text.Length > 0 ? box.Text : null;
    }
}
