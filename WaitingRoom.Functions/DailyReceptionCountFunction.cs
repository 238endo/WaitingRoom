using System.Data;
using System.Diagnostics;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Data.SqlClient;

namespace WaitingRoom.Functions;

/// <summary>
/// タイマーで起動し、日本時間の前日の受付件数を集計して保存します。
/// </summary>
public class DailyReceptionCountFunction
{
    // このクラスの実行結果を記録するためのロガー。
    private readonly ILogger _logger;

    /// <summary>
    /// この関数で使うロガーを用意します。
    /// </summary>
    public DailyReceptionCountFunction(ILoggerFactory loggerFactory)
    {
        // .NET が起動時に用意した ILoggerFactory を、コンストラクターで受け取る（依存関係の注入）。
        // CreateLogger<T>() の T はログの分類名に使われる。ここではこのクラスの名前で記録する。
        _logger = loggerFactory.CreateLogger<DailyReceptionCountFunction>();
    }

    /// <summary>
    /// 日本時間の前日に発行した受付番号を数え、日付ごとの件数を保存し、実行状況をログに記録します。
    /// </summary>
    /// <param name="myTimer">Azure Functions が渡すタイマーの情報です。次回の予定時刻などを確認できます。</param>
    /// <param name="cancellationToken">実行の取り消しを、DB接続やSQL実行に伝えるために使います。</param>
    // Function 属性で登録する名前を、nameof でクラス名とそろえる。
    [Function(nameof(DailyReceptionCountFunction))]
    public async Task Run(
        // タイマーの設定は秒・分・時・日・月・曜日の順。15:05 UTCは日本時間の翌日0:05。
        [TimerTrigger("0 5 15 * * *")] TimerInfo myTimer,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var stage = "接続設定の読み取り";

        // 開始ログはDBに接続する前に出す。Azureでは Application Insights のログで確認できる。
        _logger.LogInformation("日次集計を開始しました。");

        try
        {
            // GetEnvironmentVariable は、実行中のアプリに渡された設定を名前で取り出す。
            // ローカルでは local.settings.json の Values、Azure では Function App のアプリ設定から渡される。
            // 設定が見つからなければ、接続する前にエラーを出して止める。
            var connectionString = Environment.GetEnvironmentVariable("WaitingRoomSqlConnection")
                ?? throw new InvalidOperationException("WaitingRoomSqlConnection が設定されていません。");

            stage = "SQLへの接続";

            // SqlConnection に接続先を渡し、OpenAsync で接続する。
            // await using を付けると、途中でエラーが出ても処理を抜けるときに接続が片付けられる。
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            _logger.LogInformation("Azure SQL Database に接続しました。");

            // UTCの現在時刻を日本時間に直す。.Date で時刻を落とし、AddDays(-1) で前日の日付にする。
            var reportDate = DateTimeOffset.UtcNow
                .ToOffset(TimeSpan.FromHours(9))
                .Date
                .AddDays(-1);

            stage = "日次集計SQLの実行";

            // CreateCommand で、この接続を使ってSQLを実行するためのオブジェクトを作る。
            // 三重の引用符で囲むと、複数行のSQLをそのまま書ける。
            await using var command = connection.CreateCommand();
            command.CommandText = """
                -- 発行日時はUTCで保存されているので、日本時間の0時から9時間引く。
                DECLARE @StartUtc datetime2 = DATEADD(hour, -9, CAST(@ReportDate AS datetime2));
                DECLARE @EndUtc datetime2 = DATEADD(day, 1, @StartUtc);

                -- 集計日の0時は含め、翌日の0時は除く。受付状態にかかわらず発行件数を数える。
                DECLARE @IssuedCount int;
                SELECT @IssuedCount = COUNT(*)
                FROM dbo.Tickets
                WHERE IssuedAtUtc >= @StartUtc
                  AND IssuedAtUtc < @EndUtc;

                -- 更新と追加の判断を1つのトランザクションにまとめ、実行時エラーが出たら取り消す。
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;

                -- まず同じ日付を更新する。ロックを維持し、同時実行で同じ日付の追加が競合するのを防ぐ。
                UPDATE dbo.DailyReceptionCounts WITH (UPDLOCK, HOLDLOCK)
                SET IssuedCount = @IssuedCount
                WHERE ReportDate = @ReportDate;

                -- @@ROWCOUNT は直前のUPDATEで更新した行数。0行なら、まだ結果がないので追加する。
                IF @@ROWCOUNT = 0
                BEGIN
                    INSERT INTO dbo.DailyReceptionCounts (ReportDate, IssuedCount)
                    VALUES (@ReportDate, @IssuedCount);
                END;

                COMMIT TRANSACTION;

                -- 保存が終わったら、ログに出す発行件数をC#に返す。
                SELECT @IssuedCount;
                """;

            // C#で求めた日付を、型付きのパラメーターとしてSQLの @ReportDate に渡す。
            command.Parameters.Add("@ReportDate", SqlDbType.Date).Value = reportDate;

            // ExecuteScalarAsync はSQLを実行して、最初の結果の1行目・1列目を返す。ここでは最後のSELECTの件数。
            var issuedCount = await command.ExecuteScalarAsync(cancellationToken);

            // ExecuteScalarAsync が返る時点で、SQL内の COMMIT によって保存が確定している。
            // {ReportDate} などの名前は、Application Insights で検索できるログ項目になる。
            _logger.LogInformation(
                "日次集計を保存しました。集計日 {ReportDate:yyyy-MM-dd}、発行件数 {IssuedCount} 件",
                reportDate,
                issuedCount);

            stage = "SQL接続の後片付け";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "日次集計を中断しました。処理段階 {Stage}、経過時間 {ElapsedMilliseconds} ms",
                stage,
                stopwatch.ElapsedMilliseconds);
            throw;
        }
        catch (Exception exception)
        {
            // 失敗した段階と例外を記録する。throw で Azure Functions にも失敗を伝える。
            _logger.LogError(
                exception,
                "日次集計に失敗しました。処理段階 {Stage}、経過時間 {ElapsedMilliseconds} ms",
                stage,
                stopwatch.ElapsedMilliseconds);
            throw;
        }

        // try を抜けると await using の後片付けも終わる。ここまで進んだら今回の実行は完了。
        _logger.LogInformation(
            "日次集計が完了しました。経過時間 {ElapsedMilliseconds} ms",
            stopwatch.ElapsedMilliseconds);
    }

    /* MEMO用。タイマーが動くことだけを確認したときのコード。
    [Function("Function1")]
    public void Run([TimerTrigger("0 * * * * *")] TimerInfo myTimer)
    {
        _logger.LogInformation("C# Timer trigger function executed at: {executionTime}", DateTime.Now);

        if (myTimer.ScheduleStatus is not null)
        {
            _logger.LogInformation("Next timer schedule at: {nextSchedule}", myTimer.ScheduleStatus.Next);
        }
    }
    */
}
