namespace PumpBot;

/// <summary>실거래 확인 창 (모양은 LiveConfirmForm.Designer.cs). [예] 를 눌러야 실거래를 시작합니다.</summary>
public partial class LiveConfirmForm : Form
{
    public LiveConfirmForm()
    {
        InitializeComponent();
        ActiveControl = btnCancel;     // Enter 를 잘못 눌러도 시작되지 않도록 기본 선택은 [아니오]
    }

    /// <summary>안내 문구에 들어갈 값을 채웁니다. (문구를 바꾸고 싶으면 여기를 고치세요)</summary>
    public void Configure(string wallet, double buySol, double maxTotalSpendSol, int maxOpenPositions)
    {
        lblMessage.Text =
            "실거래 모드입니다. 실제 돈이 오갑니다.\n\n" +
            $"봇 지갑: {wallet}\n" +
            $"1회 매수 {buySol} SOL · 이번 실행 총 지출 한도 {maxTotalSpendSol} SOL · 동시 보유 {maxOpenPositions}개\n\n" +
            "대부분의 신규 토큰은 손실로 끝납니다. 잃어도 되는 금액만 쓰세요.\n" +
            "실거래를 시작할까요?";
    }
}
