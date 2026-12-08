import { useEffect, useState } from "react";
import type { Api } from "../api";
import type { Destination, StoredFile } from "../types";
import { formatBytes, formatDate } from "../format";

interface Props {
  api: Api;
  destination: Destination;
  refreshKey: number;
}

export function RecentFiles({ api, destination, refreshKey }: Props) {
  const [files, setFiles] = useState<StoredFile[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    setFiles(null);
    setError(null);
    api
      .recentFiles(destination.id)
      .then((result) => !cancelled && setFiles(result))
      .catch((e: Error) => !cancelled && setError(e.message));
    return () => {
      cancelled = true;
    };
  }, [api, destination.id, refreshKey, reload]);

  return (
    <section className="card">
      <div className="section-head">
        <h2>Recent files in {destination.displayName}</h2>
        <button className="link" onClick={() => setReload((r) => r + 1)}>
          Refresh
        </button>
      </div>

      {error && <p className="error-text">{error}</p>}
      {!error && files === null && <p className="muted">Loading…</p>}
      {files?.length === 0 && <p className="muted">Nothing uploaded in the last 31 days.</p>}

      {files && files.length > 0 && (
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th scope="col">File</th>
                <th scope="col" className="num">
                  Size
                </th>
                <th scope="col">Uploaded</th>
              </tr>
            </thead>
            <tbody>
              {files.map((file) => (
                <tr key={file.path}>
                  <td title={file.path}>{file.name}</td>
                  <td className="num">{formatBytes(file.sizeBytes)}</td>
                  <td>{formatDate(file.lastModified)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
