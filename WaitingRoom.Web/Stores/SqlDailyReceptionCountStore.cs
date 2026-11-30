using System.Data;
using Microsoft.Data.SqlClient;

namespace WaitingRoom.Web.Stores;

/// <summary>
/// Azure SQLに保存された日次集計を読み取ります。
/// </summary>
public sealed class SqlDailyReceptionCountStore(string connectionString)
{
    /// <summary>
    /// 指定期間の集計結果を取得し、集計日と発行件数の組み合わせを返します。
    /// </summary>
    /// <param name="startDate">取得に含める最初の日付です。</param>
    /// <param name="endDateExclusive">取得に含めない終了日です。</param>
    /// <param name="cancellationToken">接続や読み取りの取り消しに使います。</param>
    public async Task<Dictionary<DateOnly, int>> GetCountsAsync(
        DateOnly startDate,
        DateOnly endDateExclusive,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT ReportDate, IssuedCount
            FROM dbo.DailyReceptionCounts
            WHERE ReportDate >= @StartDate
              AND ReportDate < @EndDateExclusive;
            """;

        // 日付はSQLの文字列に埋め込まず、date型のパラメーターで渡す。
        command.Parameters.Add("@StartDate", SqlDbType.Date).Value = startDate;
        command.Parameters.Add("@EndDateExclusive", SqlDbType.Date).Value = endDateExclusive;

        // SELECTの結果を1行ずつ読み、日付をキーにして件数を保存する。
        var counts = new Dictionary<DateOnly, int>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var reportDate = DateOnly.FromDateTime(reader.GetDateTime(0));
            var issuedCount = reader.GetInt32(1);
            counts.Add(reportDate, issuedCount);
        }

        return counts;
    }
}