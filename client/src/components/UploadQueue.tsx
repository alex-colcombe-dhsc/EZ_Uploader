import type { UploadReceipt } from "../types";
import { formatBytes } from "../format";

export interface QueueItem {
  id: string;
  file: File;
  destinationName: string;
  status: "queued" | "uploading" | "done" | "failed";
  progress: number;
  receipt?: UploadReceipt;
  error?: string;
}

const statusLabel: Record<QueueItem["status"], string> = {
  queued: "Waiting",
  uploading: "Uploading",
  done: "Uploaded",
  failed: "Failed",
};

export function UploadQueue({ items, onClear }: { items: QueueItem[]; onClear: () => void }) {
  const finished = items.some((i) => i.status === "done" || i.status === "failed");

  return (
    <section className="card">
      <div className="section-head">
        <h2>This session</h2>
        {finished && (
          <button className="link" onClick={onClear}>
            Clear finished
          </button>
        )}
      </div>

      <ul className="queue" aria-live="polite">
        {items.map((item) => (
          <li key={item.id} className={`queue-item ${item.status}`}>
            <div className="queue-row">
              <span className="file-name">{item.file.name}</span>
              <span className={`tag ${item.status}`}>{statusLabel[item.status]}</span>
            </div>
            <div className="queue-meta">
              {formatBytes(item.file.size)} to {item.destinationName}
            </div>

            {item.status === "uploading" && (
              <progress max={1} value={item.progress} aria-label={`Uploading ${item.file.name}`} />
            )}

            {item.error && <p className="error-text">{item.error}</p>}

            {item.receipt && (
              <dl className="receipt">
                <dt>Saved as</dt>
                <dd>
                  <code>
                    {item.receipt.fileSystem}/{item.receipt.path}
                  </code>
                </dd>
                <dt>SHA-256</dt>
                <dd>
                  <code>{item.receipt.sha256}</code>
                </dd>
              </dl>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
