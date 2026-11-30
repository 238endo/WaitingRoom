import * as React from 'react';
import DailyReports, { type DailyReport } from './components/reception/DailyReports';
import { mountReact } from './mountReact';

function ReceptionHistory() {
    // 一覧の null は「まだ取得していない」。個別の件数の null は「その日は未集計」。
    const [reports, setReports] = React.useState<DailyReport[] | null>(null);
    const [hasError, setHasError] = React.useState(false);

    // 履歴ページが表示されたときに、保存済みの日次集計を1回取得する。
    React.useEffect(() => {
        const controller = new AbortController();

        async function loadDailyReports() {
            try {
                const response = await fetch('/api/reports/daily', {
                    signal: controller.signal,
                });
                if (!response.ok) {
                    throw new Error(`HTTP ${response.status}`);
                }

                const dailyReports: DailyReport[] = await response.json();
                setReports(dailyReports);
            } catch (error) {
                // ページを離れて通信を取り消したときは、エラーメッセージを出さない。
                if (!controller.signal.aborted) {
                    setHasError(true);
                    console.error('[受付件数の履歴] 日次集計の取得に失敗', error);
                }
            }
        }

        void loadDailyReports();

        // useEffect が終わるときの片付け処理。進行中の通信を取り消す。
        return () => controller.abort();
    }, []);

    return <DailyReports reports={reports} hasError={hasError} />;
}

// ReceptionHistory.cshtml が用意した場所に、履歴の画面を表示する。
mountReact('reception-history-root', <ReceptionHistory />);
