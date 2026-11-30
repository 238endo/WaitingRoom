using Microsoft.AspNetCore.Mvc;
using WaitingRoom.Web.Models;
using WaitingRoom.Web.Services;

namespace WaitingRoom.Web.Controllers;

/// <summary>
/// 受付画面からの日次集計の取得リクエストを受け取ります。
/// </summary>
[ApiController]
[Route("api/reports")]
public sealed class DailyReportsController(DailyReportsService service) : ControllerBase
{
    /// <summary>
    /// 前日までの7日分の発行件数を取得し、HTTP 200で返します。
    /// </summary>
    [HttpGet("daily")]
    public async Task<ActionResult<IReadOnlyList<DailyReceptionCountResponse>>> Get(
        CancellationToken cancellationToken)
    {
        var reports = await service.GetDailyReportsAsync(cancellationToken);
        return Ok(reports);
    }
}