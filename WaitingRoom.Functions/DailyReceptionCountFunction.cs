using System.Data;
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
    /// 日本時間の前日に発行した受付番号を数え、日付ごとの件数を保存してログに記録します。
    /// </summary>
    /// <param name="myTimer">Azure Functions が渡すタイマーの情報です。次回の予定時刻などを確認できます。</param>
    /// <param name="cancellationToken">実行の取り消しを、DB接続やSQL実行に伝えるために使います。</param>
    // Function 属性で登録する名前を、nameof でクラス名とそろえる。
    [Function(nameof(DailyReceptionCountFunction))]
    public async Task Run(
    // TimerTrigger 属性が呼び出し時刻を決める。秒・分・時・日・月・曜日の順で、今は動作確認用に毎分0秒。
    // AzureではUTCで指定する。15:05 UTCは日本時間の翌日0:05。
    [TimerTrigger("0 5 15 * * *")] TimerInfo myTimer,
        CancellationToken cancellationToken)
    {
        // GetEnvironmentVariable は、実行中のアプリに渡された設定を名前で取り出す。
        // ローカルでは local.settings.json の Values、Azure では Function App のアプリ設定から渡される。
        // 設定が見つからなければ、接続する前にエラーを出して止める。
        var connectionString = Environment.GetEnvironmentVariable("WaitingRoomSqlConnection")
            ?? throw new InvalidOperationException("WaitingRoomSqlConnection が設定されていません。");

        // SqlConnection に接続先を渡し、OpenAsync で接続する。
        // await using を付けると、途中でエラーが出ても処理を抜けるときに接続が片付けられる。
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        // UTCの現在時刻を日本時間に直す。.Date で時刻を落とし、AddDays(-1) で前日の日付にする。
        var reportDate = DateTimeOffset.UtcNow
            .ToOffset(TimeSpan.FromHours(9))
            .Date
            .AddDays(-1);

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

        // F5でVisual Studioが Functions Core Tools（ローカルの実行環境）を起動すると、コンソールが開く。
        // LogInformation は情報レベルのログを記録する。日付と件数は {名前} の順に渡し、ログの項目としても扱える。
        // 「日次集計を保存しました」は下の行が出す。実行開始や Succeeded は Functions 側が出す。
        _logger.LogInformation(
            "日次集計を保存しました。集計日 {ReportDate:yyyy-MM-dd}、発行件数 {IssuedCount} 件",
            reportDate,
            issuedCount);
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
