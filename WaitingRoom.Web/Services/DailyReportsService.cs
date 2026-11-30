using WaitingRoom.Web.Models;
using WaitingRoom.Web.Stores;

namespace WaitingRoom.Web.Services;

/// <summary>
/// 受付画面に表示する日次集計を用意します。
/// </summary>
public sealed class DailyReportsService(SqlDailyReceptionCountStore? store = null)
{
    /// <summary>
    /// 日本時間の昨日から7日分の発行件数を、新しい日付から順に返します。
    /// </summary>
    public async Task<IReadOnlyList<DailyReceptionCountResponse>> GetDailyReportsAsync(
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9));
        var startDate = today.AddDays(-7);

        // メモリ保存モードではSQLのStoreが登録されないので、集計結果なしとして扱う。
        var counts = store is null
            ? null
            : await store.GetCountsAsync(startDate, today, cancellationToken);

        var reports = new List<DailyReceptionCountResponse>();

        // 昨日から1日ずつさかのぼり、保存済みの件数を探す。
        for (var daysAgo = 1; daysAgo <= 7; daysAgo++)
        {
            var reportDate = today.AddDays(-daysAgo);
            int? issuedCount = counts is not null && counts.TryGetValue(reportDate, out var count)
                ? count
                : null;

            reports.Add(new DailyReceptionCountResponse(reportDate, issuedCount));
        }

        return reports;
    }
}