# Service と Store の役割

**Service はアプリが提供する操作の窓口。Store は保存先とやり取りして、その操作に必要なデータを読み書きする。** 同じ種類のクラスなら役割は共通で、処理の中身は機能に合わせて変わる。

## 受付操作と日次レポートを並べて見る

```mermaid
flowchart TB
    subgraph Queue["受付操作"]
        direction TB
        QS["Service · QueueService<br/>受付状況の取得・発行・呼び出し・案内完了を提供"]
        QT["Store · SqlQueueStore<br/>受付状況を読み取り、採番や受付状態を更新"]
        QS -->|受付操作を依頼| QT
    end

    subgraph Reports["日次レポートの取得"]
        direction TB
        RS["Service · DailyReportsService<br/>昨日までの7日分のレポートを組み立てる"]
        RT["Store · SqlDailyReceptionCountStore<br/>指定された期間の保存済み件数を読み取る"]
        RS -->|日付の範囲を渡す| RT
    end

    QT -->|Tickets・QueueState の読み書き| DB[(Azure SQL Database)]
    RT -->|DailyReceptionCounts の読み取り| DB

    classDef service fill:#164e63,color:#ffffff,stroke:#06b6d4
    classDef store fill:#1e3a8a,color:#ffffff,stroke:#60a5fa
    class QS,RS service
    class QT,RT store
```

図はSQL保存モードでの依頼の流れ。`QueueService` は `IQueueStore` を通して依頼する。メモリ版とSQL版のどちらを使うかは、アプリ起動時に [`Program.cs`](../../WaitingRoom.Web/Program.cs) が設定から決める。

## 同じ役割でも、処理の量は違う

| 役割 | 受付操作 | 日次レポートの取得 |
|---|---|---|
| **Service** | [`QueueService`](../../WaitingRoom.Web/Services/QueueService.cs) は、たとえば「次を呼ぶ」という依頼を Store に渡して結果を返す。 | [`DailyReportsService`](../../WaitingRoom.Web/Services/DailyReportsService.cs) は、対象期間を決めて Store に依頼し、取得結果を新しい日付から7日分並べる。DBに行がない日は `null` にする。 |
| **Store** | [`SqlQueueStore`](../../WaitingRoom.Web/Stores/SqlQueueStore.cs) は、たとえば「呼び出し中がなければ次の番号を呼ぶ」という確認と更新を、同じトランザクション内で行う。 | [`SqlDailyReceptionCountStore`](../../WaitingRoom.Web/Stores/SqlDailyReceptionCountStore.cs) は、渡された日付範囲で `SELECT` を実行し、保存済みの日付と件数を返す。 |

**日次レポートで両方にループがあるのは、目的が違うから。** Store の `while` は「DBに実際にあった行」を1行ずつ読む。Service の `for` は「画面に出す7日分」を1日ずつ用意する。たとえば、DBに昨日の `0件` だけが保存されていれば、Store は1行を返し、Service は昨日の `0件` と残り6日分の `集計結果なし` に対応するデータを返す。発行履歴を数えて保存する処理は、別の [`DailyReceptionCountFunction`](../../WaitingRoom.Functions/DailyReceptionCountFunction.cs) が担当する。

## どちらに書くか迷ったとき

- **「何を返すか」を変えるなら Service。** 例として、日次レポートを7日分から14日分にする。
- **「どう読み書きするか」を変えるなら Store。** 例として、検索するテーブルを変更する。番号発行のように、確認と更新をまとめて確定する必要がある処理も、このアプリでは Store 内で行う。

## 参考資料

- アプリの処理とデータアクセスを分ける考え方は「従来の N 層アーキテクチャ アプリケーション」の節にある。 [Microsoft Learn｜一般的な Web アプリケーション アーキテクチャ](https://learn.microsoft.com/ja-jp/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures)
- Service を、アプリが提供する操作の窓口として説明している。 [Martin Fowler｜Service Layer](https://martinfowler.com/eaaCatalog/serviceLayer.html)
