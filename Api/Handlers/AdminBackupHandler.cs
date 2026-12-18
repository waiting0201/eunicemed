using EuniceMed.Api.Common;
using EuniceMed.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace EuniceMed.Api.Handlers;

/// <summary>
/// 網站設定 → 資料備份。授權在 AppRouter：**Admin only**，連清單都是 ——
/// zip 內含表單收件匣的個資與後台帳號的密碼雜湊。
/// </summary>
public sealed class AdminBackupHandler(
    BackupService               backups,
    CurrentUser                 currentUser,
    ILogger<AdminBackupHandler> logger)
{
    /// <summary>
    /// 下載連結的有效時間：只要夠瀏覽器開始下載。SAS 只在請求開始時檢查，
    /// 下載途中過期不會中斷。
    /// </summary>
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);

    public async Task<IActionResult> GetListAsync(HttpRequest req)
    {
        var jobs = await backups.ListJobsAsync(req.HttpContext.RequestAborted);

        NoStore(req);
        return new OkObjectResult(ApiResponse.Ok(jobs.Select(ToDto).ToList()));
    }

    public async Task<IActionResult> CreateAsync(HttpRequest req)
    {
        var job = await backups.EnqueueAsync(currentUser.Id, currentUser.DisplayName ?? currentUser.Email)
            ?? throw AppException.Conflict("已有一份備份正在產生，請等它完成。");

        NoStore(req);
        return new ObjectResult(ApiResponse.Ok(ToDto(job), "備份已排入，約一分鐘內開始產生。"))
        {
            StatusCode = StatusCodes.Status202Accepted,
        };
    }

    public async Task<IActionResult> GetLinkAsync(HttpRequest req, string id)
    {
        if (!BackupService.IsValidId(id)) throw AppException.NotFound("Backup");

        var job = await backups.GetJobAsync(id, req.HttpContext.RequestAborted);
        if (job is null || job.Status != BackupStatus.Done || job.FilePath is null)
            throw AppException.NotFound("Backup");

        var url = await backups.GetDownloadUriAsync(job, LinkLifetime, req.HttpContext.RequestAborted);

        // 沒有稽核表（docs/15 §8 拿掉了）；下載含個資的整包資料至少要在 log 查得到是誰、從哪裡
        logger.LogWarning("資料備份下載連結已簽發：{Id}，操作者 {UserId} {Email}，來源 {Ip}",
            job.Id, currentUser.Id, currentUser.Email, req.HttpContext.Connection.RemoteIpAddress);

        NoStore(req);
        return new OkObjectResult(ApiResponse.Ok(new BackupLinkDto(url.ToString(), Clock.Now.Add(LinkLifetime))));
    }

    /// <summary>連結與清單都不該被任何一層快取住 —— SAS 是一次性的憑證。</summary>
    private static void NoStore(HttpRequest req) =>
        req.HttpContext.Response.Headers.CacheControl = "no-store";

    /// <summary>不把 Blob 路徑與操作者 Id 外露給前端，只給畫面要用的欄位。</summary>
    private static BackupJobDto ToDto(BackupJob j) => new(
        j.Id, j.Status, j.CreatedAt, j.StartedAt, j.FinishedAt, j.CreatedByName,
        j.SizeBytes, j.TableCount, j.RowCount, j.FileCount, j.Error);

    private sealed record BackupJobDto(
        string Id, string Status, DateTime CreatedAt, DateTime? StartedAt, DateTime? FinishedAt,
        string? CreatedByName, long? SizeBytes, int? TableCount, long? RowCount, int? FileCount, string? Error);

    private sealed record BackupLinkDto(string Url, DateTime ExpiresAt);
}
