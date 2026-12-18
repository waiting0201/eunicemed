using EuniceMed.Api.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace EuniceMed.Api.Functions;

/// <summary>
/// 資料備份的背景工作：每分鐘看一次有沒有 queued 的備份，有就交給
/// <see cref="BackupService.RunPendingAsync"/>。
///
/// <para>
/// **為什麼是 Timer 而不是 QueueTrigger**：Storage Queues 擴充套件 5.4.0～5.5.6 會把需要
/// .NET 10 <c>Microsoft.Extensions.Options</c> 的 Azure SDK 拉進 host 端，Core Tools 4.8.0
/// 上整個 Function App 起不來（NTI 專案 2026-12-18 實測）。Timer 是**單例**
/// （多個執行個體也只有一個在跑，鎖放在 <c>AzureWebJobsStorage</c>）——
/// 同時只會產生一份備份，正好是要的行為。代價是按下按鈕後最多約一分鐘才開始。
/// </para>
///
/// <para>
/// **排程寫死、不走 <c>%Setting%</c>**：app setting 漏設時 host 會在啟動時就失敗，
/// 為一顆備份按鈕賭整個 API 不划算。空跑一次只是列一次 <c>backups/jobs/</c>。
/// 執行時間不受 HTTP 的 230 秒限制，上限是 host.json 的 <c>functionTimeout</c>（1 小時）。
/// </para>
/// </summary>
public sealed class BackupFunction(BackupService backups, ILogger<BackupFunction> logger)
{
    [Function(nameof(BackupFunction))]
    public async Task RunAsync([TimerTrigger("0 */1 * * * *")] TimerInfo timer, CancellationToken ct)
    {
        if (timer.IsPastDue)
            logger.LogInformation("BackupFunction 觸發延遲（前一份備份跑比較久），照常檢查。");

        try
        {
            await backups.RunPendingAsync(ct);
        }
        catch (Exception ex)
        {
            // 執行中的錯誤 BackupService 已自行收尾；到得了這裡的是「連 jobs/ 都列不出來」這一類。
            // 不往上拋，下一分鐘會再試一次。
            logger.LogError(ex, "BackupFunction 檢查排隊工作失敗");
        }
    }
}
