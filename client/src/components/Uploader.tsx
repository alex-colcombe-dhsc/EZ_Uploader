import { useEffect, useState } from "react";
import type { Api } from "../api";
import type { Destination } from "../types";
import { DropZone } from "./DropZone";
import { RecentFiles } from "./RecentFiles";
import { UploadQueue, type QueueItem } from "./UploadQueue";
import { extensionOf } from "../format";

export function Uploader({ api }: { api: Api }) {
  const [destinations, setDestinations] = useState<Destination[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string>("");
  const [queue, setQueue] = useState<QueueItem[]>([]);
  const [busy, setBusy] = useState(false);
  const [refreshKey, setRefreshKey] = useState(0);

  useEffect(() => {
    api
      .destinations()
      .then((list) => {
        setDestinations(list);
        if (list.length > 0) setSelectedId(list[0].id);
      })
      .catch((error: Error) => setLoadError(error.message));
  }, [api]);

  const destination = destinations?.find((d) => d.id === selectedId);

  const update = (id: string, change: Partial<QueueItem>) =>
    setQueue((items) => items.map((item) => (item.id === id ? { ...item, ...change } : item)));

  async function uploadAll(files: File[]) {
    if (!destination) return;

    const items: QueueItem[] = files.map((file) => {
      const extension = extensionOf(file.name);
      let error: string | undefined;
      if (!destination.allowedExtensions.includes(extension)) {
        error = `${extension ? `.${extension}` : "This"} file type isn't allowed here.`;
      } else if (file.size > destination.maxSizeMb * 1024 * 1024) {
        error = `Larger than the ${destination.maxSizeMb} MB limit.`;
      } else if (file.size === 0) {
        error = "The file is empty.";
      }
      return {
        id: crypto.randomUUID(),
        file,
        destinationName: destination.displayName,
        status: error ? "failed" : "queued",
        progress: 0,
        error,
      };
    });

    setQueue((existing) => [...items, ...existing]);
    setBusy(true);

    // One at a time keeps memory and bandwidth predictable on the server.
    for (const item of items.filter((i) => i.status === "queued")) {
      update(item.id, { status: "uploading" });
      try {
        const receipt = await api.upload(destination.id, item.file, (progress) => update(item.id, { progress }));
        update(item.id, { status: "done", progress: 1, receipt });
      } catch (error) {
        update(item.id, { status: "failed", error: error instanceof Error ? error.message : String(error) });
      }
    }

    setBusy(false);
    setRefreshKey((key) => key + 1);
  }

  if (loadError) {
    return (
      <div className="card error" role="alert">
        <h1>Couldn't load your destinations</h1>
        <p>{loadError}</p>
      </div>
    );
  }

  if (destinations === null) {
    return <p className="muted">Loading…</p>;
  }

  if (destinations.length === 0) {
    return (
      <div className="card">
        <h1>No upload destinations</h1>
        <p>
          Your account hasn't been given access to any upload destinations. Ask the data platform team to add you to the
          right group.
        </p>
      </div>
    );
  }

  return (
    <div className="stack">
      <section className="card">
        <h1>Upload files</h1>

        <label className="field-label" htmlFor="destination">
          Destination
        </label>
        <select
          id="destination"
          value={selectedId}
          disabled={busy}
          onChange={(event) => setSelectedId(event.target.value)}
        >
          {destinations.map((d) => (
            <option key={d.id} value={d.id}>
              {d.displayName}
            </option>
          ))}
        </select>

        {destination && (
          <p className="hint">
            {destination.description && <>{destination.description} </>}
            Accepts {destination.allowedExtensions.map((e) => `.${e}`).join(", ")} up to {destination.maxSizeMb} MB.
          </p>
        )}

        {destination && <DropZone destination={destination} disabled={busy} onFiles={uploadAll} />}
      </section>

      {queue.length > 0 && <UploadQueue items={queue} onClear={() => setQueue((q) => q.filter((i) => i.status === "uploading"))} />}

      {destination && <RecentFiles api={api} destination={destination} refreshKey={refreshKey} />}
    </div>
  );
}
