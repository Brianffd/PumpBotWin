namespace PumpBot;

/// <summary>경과·보유 시간을 "1시간 2분", "12분 34초" 형식으로 표시</summary>
public partial class MainForm
{
    private static string Elapsed(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(seconds)));
        return t.TotalDays >= 1 ? $"{(int)t.TotalDays}일 {t.Hours}시간"
             : t.TotalHours >= 1 ? $"{t.Hours}시간 {t.Minutes}분"
             : t.TotalMinutes >= 1 ? $"{t.Minutes}분 {t.Seconds}초"
             : $"{t.Seconds}초";
    }

    private void InitTimeColumns()
    {
        lvTokColAge.Text = "경과";
        foreach (ListView list in new[] { lvPos, lvClosed })
            foreach (ColumnHeader column in list.Columns)
                if (column.Text.StartsWith("보유", StringComparison.Ordinal)) { column.Text = "보유"; column.Width = Math.Max(column.Width, 90); }
        lvTokColAge.Width = Math.Max(lvTokColAge.Width, 90);
    }
}
