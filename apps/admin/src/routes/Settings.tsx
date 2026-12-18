import { useState, type CSSProperties } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, type BackupJob, type BackupStatus } from '@/lib/api';
import { DataTable, ListPage } from '@/components/ListPage';
import { formatBytes, toDate } from '@/lib/format';

/**
 * 網站設定（Admin 專屬 —— 授權由 AppRouter 把關，側欄入口也只對 Admin 顯示）。
 *
 * <p>
 * 目前只有「資料備份」一張卡片。docs/15 §7.4 拿掉的「設定」是站台常數那一類
 * （那些寫在前端）；這一頁放的是**作用在整個站、而不屬於任何一個內容單元**的操作，
 * 依「一個單元在它露出的地方維護」的判準，它沒有別的地方可去。
 * </p>
 */
export function Settings() {
  return (
    <ListPage eyebrow="系統" title="網站設定">
      <BackupCard />
    </ListPage>
  );
}

const isActive = (s: BackupStatus) => s === 'queued' || s === 'running';

function BackupCard() {
  const queryClient = useQueryClient();
  const [downloadError, setDownloadError] = useState<string | null>(null);
  const [downloading, setDownloading] = useState<string | null>(null);

  const { data, isPending, error } = useQuery({
    queryKey: ['backups'],
    queryFn: () => api.listBackups(),
    // 有排隊或產生中的工作才輪詢；全部結束就停 —— 這一頁可能整天開著
    refetchInterval: (q) => (q.state.data?.some((j) => isActive(j.status)) ? 3000 : false),
  });

  const create = useMutation({
    mutationFn: () => api.createBackup(),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['backups'] }),
  });

  const busy = data?.some((j) => isActive(j.status)) ?? false;

  /**
   * 先拿一條 15 分鐘的 SAS，再交給 `<a href>` 讓瀏覽器自己下載。
   * **不在列表載入時預先簽**：每簽一次就在 log 記一筆含個資的下載授權，
   * 而輪詢會讓它每 3 秒簽一輪。
   */
  async function download(job: BackupJob) {
    setDownloadError(null);
    setDownloading(job.id);
    try {
      const { url } = await api.getBackupLink(job.id);
      const a = document.createElement('a');
      a.href = url;
      a.rel = 'noopener';
      document.body.appendChild(a);
      a.click();
      a.remove();
    } catch (e) {
      setDownloadError(e instanceof Error ? e.message : '取得下載連結失敗。');
    } finally {
      setDownloading(null);
    }
  }

  return (
    <>
      <section className="panel mb-4" aria-labelledby="backup-title">
        <div className="panel-header">
          <h2 id="backup-title" className="text-[0.95rem] font-semibold">
            資料備份
          </h2>
          <button
            type="button"
            className="btn btn-primary btn-sm"
            disabled={busy || create.isPending || isPending}
            onClick={() => create.mutate()}
          >
            {busy ? '備份產生中…' : '建立備份'}
          </button>
        </div>

        <div className="panel-body flex flex-col gap-3 text-[0.875rem]">
          <p className="max-w-[68ch]" style={{ color: 'var(--text-secondary)' }}>
            {/* 一句一行寫成字串相加：JSX 的換行會變成空格，夾在中文句子之間很顯眼 */}
            {'把整個資料庫（每張表一個 JSON 檔）和所有上傳的圖片、PDF 打包成一個 zip。' +
              '按下後約一分鐘內開始產生，圖片多時需要數分鐘，這段時間可以離開本頁。' +
              '系統只保留最近 5 份，更舊的會自動刪除。這裡只能匯出，不提供還原。'}
          </p>

          <p role="note" className="alert max-w-[68ch]">
            {'備份檔內含表單收件匣的個人資料，以及後台帳號的密碼雜湊。' +
              '請存放在只有管理者能存取的位置，不要以電子郵件或通訊軟體傳送，用完即刪除。'}
          </p>

          {create.error && (
            <p role="alert" className="alert max-w-[68ch]">
              {create.error.message}
            </p>
          )}
          {downloadError && (
            <p role="alert" className="alert max-w-[68ch]">
              {downloadError}
            </p>
          )}
        </div>
      </section>

      <DataTable
        columns={6}
        isPending={isPending}
        error={error}
        isEmpty={data?.length === 0}
        emptyText="還沒有備份。按「建立備份」產生第一份。"
        head={
          <tr>
            <th className="w-44">建立時間（台北）</th>
            <th className="w-28">狀態</th>
            <th>內容</th>
            <th className="w-24 text-right">大小</th>
            <th className="w-36">建立者</th>
            <th className="w-20" />
          </tr>
        }
      >
        {data?.map((job) => (
          <tr key={job.id}>
            <td>
              <span className="mono text-[0.78rem]">{formatTaipei(job.createdAt)}</span>
            </td>
            <td>
              <BackupStatusTag status={job.status} />
            </td>
            <td className="max-w-0">
              {job.status === 'done' ? (
                <span className="text-[0.82rem]">
                  <span className="mono">{fmt(job.tableCount)}</span> 張表、
                  <span className="mono">{fmt(job.rowCount)}</span> 筆資料、
                  <span className="mono">{fmt(job.fileCount)}</span> 個檔案
                </span>
              ) : job.status === 'failed' ? (
                <span className="block truncate text-[0.82rem]" style={{ color: 'var(--red)' }} title={job.error ?? undefined}>
                  {job.error ?? '產生失敗。'}
                </span>
              ) : (
                <span className="text-[0.82rem]" style={{ color: 'var(--text-muted)' }}>
                  {job.status === 'queued' ? '等待開始，約一分鐘內' : '正在打包資料庫與檔案'}
                </span>
              )}
            </td>
            <td className="text-right">
              <span className="mono text-[0.78rem]">
                {job.sizeBytes != null ? formatBytes(job.sizeBytes) : '—'}
              </span>
            </td>
            <td className="max-w-0">
              <span className="block truncate text-[0.82rem]">{job.createdByName ?? '—'}</span>
            </td>
            <td>
              {job.status === 'done' && (
                <button
                  type="button"
                  className="btn btn-sm btn-ghost"
                  disabled={downloading === job.id}
                  onClick={() => download(job)}
                >
                  {downloading === job.id ? '準備中…' : '下載'}
                </button>
              )}
            </td>
          </tr>
        ))}
      </DataTable>
    </>
  );
}

/**
 * 備份狀態。與 `StatusTag` 同一個語言：**形狀帶資訊，不只靠顏色**（docs/03 §8.1）。
 * 排隊是空心、產生中是半滿且呼吸（減少動態效果時由全域規則關掉）、
 * 完成是實心、失敗是紅色斜線。
 */
const BACKUP_STATUS: Record<BackupStatus, { label: string; className?: string; style: CSSProperties }> = {
  queued: { label: '排隊中', style: { border: '1px solid var(--text-muted)' } },
  running: {
    label: '產生中',
    className: 'animate-pulse',
    style: {
      border: '1px solid var(--accent)',
      background: 'linear-gradient(90deg,var(--accent) 50%,transparent 50%)',
    },
  },
  done: { label: '完成', style: { background: 'var(--text-primary)' } },
  failed: {
    label: '失敗',
    style: { background: 'repeating-linear-gradient(135deg,var(--red) 0 2px,transparent 2px 4px)' },
  },
};

function BackupStatusTag({ status }: { status: BackupStatus }) {
  const s = BACKUP_STATUS[status] ?? BACKUP_STATUS.failed;
  return (
    <span className="badge" style={status === 'failed' ? { color: 'var(--red)' } : undefined}>
      <span aria-hidden className={`h-2 w-2 shrink-0 rounded-[2px] ${s.className ?? ''}`} style={s.style} />
      {s.label}
    </span>
  );
}

/** 備份是給台北的管理者看的，不跟著瀏覽器時區走 —— 檔名也是台北時間，兩邊要對得上。 */
function formatTaipei(iso: string): string {
  return toDate(iso).toLocaleString('zh-TW', { timeZone: 'Asia/Taipei', hour12: false });
}

function fmt(n: number | null): string {
  return n == null ? '—' : n.toLocaleString('zh-TW');
}
