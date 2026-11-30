namespace WaitingRoom.Web.Models;

/// <summary>
/// 受付画面に返す、1日分の発行件数です。
/// </summary>
/// <param name="ReportDate">日本時間の集計日です。</param>
/// <param name="IssuedCount">発行件数です。未集計の場合は null です。</param>
public sealed record DailyReceptionCountResponse(
    DateOnly ReportDate,
    int? IssuedCount);