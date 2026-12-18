using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EuniceMed.Api.Common;
using EuniceMed.Api.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EuniceMed.Api.Services;

/// <summary>
/// 一次備份工作的狀態。存成 <c>backups/jobs/{Id}.json</c>，**不進資料庫** ——
/// 備份本身就在讀整個資料庫，狀態另放才不會互相影響，也不必為此加一支 migration。
/// </summary>
public sealed class BackupJob
{
    public required string Id { get; init; }

    /// <summary><c>queued</c>／<c>running</c>／<c>done</c>／<c>failed</c>。</summary>
    public string Status { get; set; } = BackupStatus.Queued;

    public DateTime  CreatedAt  { get; init; }
    public DateTime? StartedAt  { get; set; }
    public DateTime? FinishedAt { get; set; }

    public Guid?   CreatedBy     { get; init; }
    public string? CreatedByName { get; init; }

    /// <summary>zip 在 backups 容器裡的路徑；開始執行前為 null。</summary>
    public string? FilePath   { get; set; }
    public long?   SizeBytes  { get; set; }
    public int?    TableCount { get; set; }
    public long?   RowCount   { get; set; }
    public int?    FileCount  { get; set; }
    public string? Error      { get; set; }
}

public static class BackupStatus
{
    public const string Queued  = "queued";
    public const string Running = "running";
    public const string Done    = "done";
    public const string Failed  = "failed";

    public static bool IsActive(string status) => status is Queued or Running;
}

/// <summary>
/// 資料備份：整個資料庫轉 JSON ＋ 上傳檔容器的原檔，打包成一個 zip（docs/04 §備份）。
///
/// <para>
/// **為什麼走背景工作**：Functions 的單一 HTTP 請求約 230 秒就會被前端負載平衡切斷，
/// 而圖片只會越來越多。所以「建立備份」只寫一個 queued 狀態檔（<see cref="EnqueueAsync"/>），
/// <see cref="Functions.BackupFunction"/>（每分鐘的 Timer）撿起來執行，把 zip **串流**寫進
/// 私有的 backups 容器 —— 不在記憶體或暫存檔裡組整包。完成後後台拿一條 15 分鐘的唯讀 SAS，
/// 讓瀏覽器直接從 Blob 下載。
/// </para>
///
/// <para>
/// **只做匯出，不做還原**。<c>manifest.json</c> 記下最新的 MigrationId 與每張表的筆數，
/// 日後要還原時才知道這份資料對應哪一版 schema。
/// </para>
/// </summary>
public sealed class BackupService(
    AppDbContext           db,
    IBlobStorageService    blobs,
    ILogger<BackupService> logger)
{
    /// <summary>保留最近幾份（不論成敗）；更舊的在下一份跑完時連同 zip 刪掉。</summary>
    public const int KeepCount = 5;

    /// <summary>
    /// 排隊或執行中超過這麼久就視為中斷。執行到一半被平台回收時狀態檔會停在 running，
    /// 不這樣處理的話「已有備份進行中」會永遠擋住下一次。functionTimeout 是 1 小時，留一倍餘裕。
    /// </summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(2);

    private const string JobsPrefix = "jobs/";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy   = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// 表資料的 JSON：中文照原字輸出（預設會跳成 <c>\uXXXX</c>，檔案大一倍且人讀不了）。
    /// 這是給人下載的檔案，不會被嵌進 HTML，放寬跳脫沒有 XSS 的顧慮。
    /// </summary>
    private static readonly JsonWriterOptions RowWriter = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private string Container => blobs.BackupsContainer;

    // ── 狀態檔 ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<BackupJob>> ListJobsAsync(CancellationToken ct = default)
    {
        var entries = await blobs.ListAsync(Container, JobsPrefix, ct);
        var jobs    = new List<BackupJob>();

        foreach (var (path, _) in entries.Where(e => e.Path.EndsWith(".json", StringComparison.Ordinal)))
        {
            var job = await LoadAsync(path, ct);
            if (job is not null) jobs.Add(MarkStale(job));
        }

        return jobs.OrderByDescending(j => j.CreatedAt).ThenByDescending(j => j.Id, StringComparer.Ordinal).ToList();
    }

    public async Task<BackupJob?> GetJobAsync(string id, CancellationToken ct = default) =>
        await LoadAsync(JobPath(id), ct) is { } job ? MarkStale(job) : null;

    private async Task<BackupJob?> LoadAsync(string path, CancellationToken ct)
    {
        var text = await blobs.ReadTextAsync(Container, path, ct);
        if (text is null) return null;

        try { return JsonSerializer.Deserialize<BackupJob>(text, Json); }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "備份狀態檔讀不懂，略過：{Path}", path);
            return null;
        }
    }

    private Task SaveAsync(BackupJob job, CancellationToken ct = default) =>
        blobs.WriteTextAsync(Container, JobPath(job.Id), JsonSerializer.Serialize(job, Json), "application/json", ct);

    private static string JobPath(string id) => $"{JobsPrefix}{id}.json";

    /// <summary>只改回傳的物件、不寫回去：判斷依據是時間，下次讀到結果一樣。</summary>
    private static BackupJob MarkStale(BackupJob job)
    {
        if (BackupStatus.IsActive(job.Status) && Clock.Now - job.CreatedAt > StaleAfter)
        {
            job.Status = BackupStatus.Failed;
            job.Error ??= "逾時未完成（執行中斷），請重新建立。";
        }
        return job;
    }

    /// <summary>32 位小寫 hex（<c>Guid.ToString("N")</c>）。擋在讀 Blob 之前，路徑不會被帶出 jobs/ 之外。</summary>
    public static bool IsValidId(string id) =>
        id.Length == 32 && id.All(char.IsAsciiHexDigitLower);

    // ── 排隊 ────────────────────────────────────────────────────────────

    /// <summary>建立 queued 狀態檔，等 Timer 撿走。已有排隊／執行中的工作時回 null（由呼叫端回 409）。</summary>
    public async Task<BackupJob?> EnqueueAsync(Guid? userId, string? userName, CancellationToken ct = default)
    {
        if ((await ListJobsAsync(ct)).Any(j => BackupStatus.IsActive(j.Status)))
            return null;

        var job = new BackupJob
        {
            Id            = Guid.NewGuid().ToString("N"),
            CreatedAt     = Clock.Now,
            CreatedBy     = userId,
            CreatedByName = userName,
        };
        await SaveAsync(job, ct);

        // 兩個請求幾乎同時進來時，上面的檢查兩邊都會通過。寫完再看一次：
        // 若有另一份更早（或同時間而 Id 較小）的進行中工作，讓出、刪掉自己這份。
        var winner = (await ListJobsAsync(ct))
            .Where(j => BackupStatus.IsActive(j.Status))
            .OrderBy(j => j.CreatedAt).ThenBy(j => j.Id, StringComparer.Ordinal)
            .First();
        if (winner.Id != job.Id)
        {
            await blobs.DeleteAsync(Container, JobPath(job.Id), ct);
            return null;
        }

        logger.LogInformation("資料備份已排隊：{Id}，操作者 {UserId}", job.Id, userId);
        return job;
    }

    // ── 下載連結 ────────────────────────────────────────────────────────

    public Task<Uri> GetDownloadUriAsync(BackupJob job, TimeSpan lifetime, CancellationToken ct = default) =>
        blobs.GetReadSasUriAsync(Container, job.FilePath!, lifetime,
            $"eunicemed-backup-{Clock.Taipei(job.CreatedAt):yyyyMMdd-HHmmss}.zip", ct);

    // ── 執行（由 BackupFunction 呼叫）────────────────────────────────────

    /// <summary>撿最早一份 queued 的工作來跑；沒有就什麼都不做（每分鐘一次，絕大多數是這種情形）。</summary>
    public async Task RunPendingAsync(CancellationToken ct)
    {
        var next = (await ListJobsAsync(ct))
            .Where(j => j.Status == BackupStatus.Queued)
            .OrderBy(j => j.CreatedAt)
            .FirstOrDefault();

        if (next is not null) await RunAsync(next, ct);
    }

    private async Task RunAsync(BackupJob job, CancellationToken ct)
    {
        job.Status    = BackupStatus.Running;
        job.StartedAt = Clock.Now;
        job.FilePath  = $"{Clock.Taipei(job.CreatedAt):yyyyMMdd-HHmmss}-{job.Id}.zip";
        job.Error     = null;
        await SaveAsync(job, ct);

        try
        {
            var (manifest, size) = await WriteZipAsync(job, ct);

            job.Status     = BackupStatus.Done;
            job.FinishedAt = Clock.Now;
            job.SizeBytes  = size;
            job.TableCount = manifest.Tables.Count;
            job.RowCount   = manifest.Tables.Sum(t => t.Rows);
            job.FileCount  = manifest.Containers.Sum(c => c.Files);
            await SaveAsync(job, CancellationToken.None);

            logger.LogInformation("資料備份完成：{Id}，{Tables} 張表 {Rows} 列、{Files} 個檔案、{Bytes} bytes",
                job.Id, job.TableCount, job.RowCount, job.FileCount, job.SizeBytes);
        }
        catch (Exception ex)
        {
            // 不往上拋：一份失敗的備份被重試只是多花幾倍時間與流量。
            // 原因寫進狀態檔，後台看得到，由操作者決定要不要重來。
            logger.LogError(ex, "資料備份失敗：{Id}", job.Id);

            job.Status     = BackupStatus.Failed;
            job.FinishedAt = Clock.Now;
            job.Error      = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;

            // 取消權杖可能已經觸發（host 關閉），收尾不能再用它
            try
            {
                await SaveAsync(job, CancellationToken.None);
                // 半成品不要留著被誤下載
                await blobs.DeleteAsync(Container, job.FilePath, CancellationToken.None);
            }
            catch (Exception cleanup)
            {
                logger.LogWarning(cleanup, "備份失敗後收尾也失敗：{Id}（狀態檔會在 2 小時後自動顯示為失敗）", job.Id);
            }
        }

        await PruneAsync();
    }

    private sealed record TableManifest(string Name, long Rows);
    private sealed record ContainerManifest(string Name, int Files, long Bytes, int Missing);
    private sealed record Manifest(
        string Format, DateTime CreatedAtUtc, string? CreatedBy, string? LatestMigration,
        List<TableManifest> Tables, List<ContainerManifest> Containers);

    /// <summary>寫出整份 zip，回傳 manifest 與檔案大小。</summary>
    private async Task<(Manifest Manifest, long Bytes)> WriteZipAsync(BackupJob job, CancellationToken ct)
    {
        var tables     = new List<TableManifest>();
        var containers = new List<ContainerManifest>();
        Manifest manifest;
        long size;

        await using (var blobStream = await blobs.OpenWriteAsync(Container, job.FilePath!, "application/zip", ct))
        await using (var counted    = new CountingStream(blobStream))
        {
            // Create 模式可以寫進不能 seek 的串流：每個 entry 以 data descriptor 收尾，不必回頭改標頭。
            // 代價是 entry.Length 讀不到 —— 大小一律自己數（CountingStream）。
            await using (var zip = new ZipArchive(counted, ZipArchiveMode.Create, leaveOpen: true))
            {
                await using var conn = new SqlConnection(db.Database.GetConnectionString());
                await conn.OpenAsync(ct);

                foreach (var (schema, table) in TableNames())
                {
                    ct.ThrowIfCancellationRequested();
                    var rows = await WriteTableAsync(zip, conn, schema, table, ct);
                    tables.Add(new TableManifest($"{schema}.{table}", rows));
                }

                var latestMigration = await LatestMigrationAsync(conn, ct);

                foreach (var container in blobs.UploadContainers)
                {
                    ct.ThrowIfCancellationRequested();
                    containers.Add(await WriteContainerAsync(zip, container, ct));
                }

                manifest = new Manifest(
                    Format:          "EuniceMed backup v1 — db/{schema}.{table}.json：每張表一個 JSON 陣列（欄位照資料庫原名，datetime2 為 UTC、不帶時區）；blobs/{container}/{相對路徑}：Blob 原檔",
                    CreatedAtUtc:    job.CreatedAt,
                    CreatedBy:       job.CreatedByName,
                    LatestMigration: latestMigration,
                    Tables:          tables,
                    Containers:      containers);

                var entry = zip.CreateEntry("manifest.json", CompressionLevel.Optimal);
                await using (var es = await entry.OpenAsync(ct))
                    await JsonSerializer.SerializeAsync(es, manifest,
                        new JsonSerializerOptions(Json) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }, ct);
            }
            // zip 關閉時才寫出中央目錄；之後的位元組數才是整份檔案的大小
            size = counted.BytesWritten;
        }

        return (manifest, size);
    }

    /// <summary>
    /// 要匯出的資料表：從 EF 模型取，新增的表自動納入，不必另外維護清單。
    /// 再補上 <c>__EFMigrationsHistory</c> —— 它不在模型裡，卻是判斷 schema 版本唯一的依據。
    /// </summary>
    private IEnumerable<(string Schema, string Table)> TableNames()
    {
        var names = db.Model.GetEntityTypes()
            .Where(t => t.GetTableName() is not null && t.GetViewName() is null)
            .Select(t => (Schema: t.GetSchema() ?? "dbo", Table: t.GetTableName()!))
            .Distinct()
            .OrderBy(t => t.Schema, StringComparer.Ordinal).ThenBy(t => t.Table, StringComparer.Ordinal)
            .ToList();

        names.Add(("dbo", "__EFMigrationsHistory"));
        return names;
    }

    private static async Task<long> WriteTableAsync(
        ZipArchive zip, SqlConnection conn, string schema, string table, CancellationToken ct)
    {
        var entry = zip.CreateEntry($"db/{schema}.{table}.json", CompressionLevel.Optimal);
        await using var es     = await entry.OpenAsync(ct);
        await using var writer = new Utf8JsonWriter(es, RowWriter);

        // 名稱來自 EF 模型而非使用者輸入；仍照 QUOTENAME 的規則跳脫 ]，防的是表名本身含 ]
        await using var cmd = new SqlCommand(
            $"SELECT * FROM [{schema.Replace("]", "]]")}].[{table.Replace("]", "]]")}]", conn)
        {
            CommandTimeout = 300,
        };
        await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct);

        var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        long rows = 0;

        writer.WriteStartArray();
        while (await reader.ReadAsync(ct))
        {
            writer.WriteStartObject();
            for (var i = 0; i < columns.Length; i++)
            {
                writer.WritePropertyName(columns[i]);
                // SequentialAccess：每一欄只能依序讀一次，IsDBNull 與 GetValue 必須成對、照順序
                WriteValue(writer, await reader.IsDBNullAsync(i, ct) ? null : reader.GetValue(i));
            }
            writer.WriteEndObject();

            // 逐批沖出去：大表不會整份留在 writer 的緩衝裡
            if (++rows % 200 == 0) await writer.FlushAsync(ct);
        }
        writer.WriteEndArray();
        await writer.FlushAsync(ct);

        return rows;
    }

    private static void WriteValue(Utf8JsonWriter w, object? value)
    {
        switch (value)
        {
            case null:             w.WriteNullValue(); break;
            case string s:         w.WriteStringValue(s); break;
            case bool b:           w.WriteBooleanValue(b); break;
            case byte n:           w.WriteNumberValue(n); break;
            case short n:          w.WriteNumberValue(n); break;
            case int n:            w.WriteNumberValue(n); break;
            case long n:           w.WriteNumberValue(n); break;
            case decimal n:        w.WriteNumberValue(n); break;
            case double n:         w.WriteNumberValue(n); break;
            case float n:          w.WriteNumberValue(n); break;
            case Guid g:           w.WriteStringValue(g); break;
            // datetime2 沒有時區；照原值輸出、不加 Z，免得還原時又被換算一次（本專案存的是 UTC）
            case DateTime d:       w.WriteStringValue(d.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)); break;
            case DateTimeOffset d: w.WriteStringValue(d); break;
            case TimeSpan t:       w.WriteStringValue(t.ToString("c", CultureInfo.InvariantCulture)); break;
            case byte[] bytes:     w.WriteBase64StringValue(bytes); break;   // rowversion 等
            default:               w.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }

    private static async Task<string?> LatestMigrationAsync(SqlConnection conn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            "SELECT TOP 1 MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId DESC", conn);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    private async Task<ContainerManifest> WriteContainerAsync(ZipArchive zip, string container, CancellationToken ct)
    {
        var items  = await blobs.ListAsync(container, ct: ct);
        int files  = 0, missing = 0;
        long bytes = 0;

        foreach (var (path, _) in items.OrderBy(i => i.Path, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();

            // 列完到下載之間被刪掉（編輯者剛好換圖）就略過並記數；不讓整份備份因一個檔案失敗
            await using var source = await blobs.OpenReadAsync(container, path, ct);
            if (source is null) { missing++; continue; }

            // 圖片、PDF 本身已壓縮，再壓只是白花 CPU；其他（JSON、SVG、文字）才壓
            var level = IsAlreadyCompressed(path) ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
            var entry = zip.CreateEntry($"blobs/{container}/{path}", level);

            await using (var es = await entry.OpenAsync(ct))
            await using (var counted = new CountingStream(es))
            {
                await source.CopyToAsync(counted, ct);
                bytes += counted.BytesWritten;
            }

            files++;
        }

        return new ContainerManifest(container, files, bytes, missing);
    }

    private static readonly HashSet<string> CompressedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".avif", ".heic", ".pdf", ".zip", ".mp4", ".webm",
    };

    private static bool IsAlreadyCompressed(string path) =>
        CompressedExtensions.Contains(Path.GetExtension(path));

    // ── 保留份數 ────────────────────────────────────────────────────────

    /// <summary>只留最近 <see cref="KeepCount"/> 份已結束（完成或失敗）的，更舊的連同 zip 一起刪。</summary>
    private async Task PruneAsync()
    {
        try
        {
            var jobs = await ListJobsAsync();
            foreach (var old in jobs.Where(j => !BackupStatus.IsActive(j.Status)).Skip(KeepCount))
            {
                if (old.FilePath is not null)
                    await blobs.DeleteAsync(Container, old.FilePath);
                await blobs.DeleteAsync(Container, JobPath(old.Id));
                logger.LogInformation("已刪除舊備份：{Id}", old.Id);
            }
        }
        catch (Exception ex)
        {
            // 清不掉舊備份不影響這一份；Storage 的 30 天 lifecycle 規則是第二道（infra/main.bicep）
            logger.LogWarning(ex, "清除舊備份失敗");
        }
    }

    /// <summary>
    /// 計算實際寫出的位元組數。**不負責關閉內層串流** —— 呼叫端各自 using，
    /// 重複 dispose Blob 寫入串流會重複 commit。
    /// Blob 寫入串流與 Create 模式的 zip entry 都讀不到 Length，只能自己數。
    /// </summary>
    private sealed class CountingStream(Stream inner) : Stream
    {
        public long BytesWritten { get; private set; }

        public override bool CanRead  => false;
        public override bool CanSeek  => false;
        public override bool CanWrite => true;
        public override long Length   => throw new NotSupportedException();
        public override long Position { get => BytesWritten; set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            BytesWritten += count;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            await inner.WriteAsync(buffer, ct);
            BytesWritten += buffer.Length;
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken ct) => inner.FlushAsync(ct);
        public override int  Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
