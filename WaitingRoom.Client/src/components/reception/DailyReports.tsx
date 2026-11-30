import * as React from 'react';

// APIのJSONに合わせた型。日付は「2026-11-29」のような文字列で届く。
export type DailyReport = {
    reportDate: string;
    issuedCount: number | null;
};

type DailyReportsProps = {
    reports: DailyReport[] | null;
    hasError: boolean;
};

function DailyReports({ reports, hasError }: DailyReportsProps) {
    return (
        <section aria-labelledby="daily-reports-title">
            <h1 id="daily-reports-title">受付件数の履歴</h1>

            {hasError && <p role="alert">受付件数を読み込めませんでした。</p>}
            {!hasError && reports === null && <p role="status">受付件数を取得中…</p>}

            {reports !== null && (
                <div className="table-responsive">
                    <table className="table">
                        <thead>
                            <tr>
                                <th scope="col">日付</th>
                                <th scope="col">発行件数</th>
                            </tr>
                        </thead>
                        <tbody>
                            {/* 集計日を行の目印にする。0件と区別するため、null のときだけ「集計結果なし」にする。 */}
                            {reports.map(({ reportDate, issuedCount }) => (
                                <tr key={reportDate}>
                                    <td>{reportDate}</td>
                                    <td>{issuedCount === null ? '集計結果なし' : `${issuedCount}件`}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}
        </section>
    );
}

export default DailyReports;
