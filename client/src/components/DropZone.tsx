import { useRef, useState, type DragEvent } from "react";
import type { Destination } from "../types";

interface Props {
  destination: Destination;
  disabled: boolean;
  onFiles: (files: File[]) => void;
}

export function DropZone({ destination, disabled, onFiles }: Props) {
  const input = useRef<HTMLInputElement>(null);
  const [dragging, setDragging] = useState(false);

  function handleDrop(event: DragEvent) {
    event.preventDefault();
    setDragging(false);
    if (disabled) return;
    const files = Array.from(event.dataTransfer.files);
    if (files.length > 0) onFiles(files);
  }

  return (
    <div
      className={`dropzone${dragging ? " dragging" : ""}${disabled ? " disabled" : ""}`}
      onDragOver={(event) => {
        event.preventDefault();
        if (!disabled) setDragging(true);
      }}
      onDragLeave={() => setDragging(false)}
      onDrop={handleDrop}
    >
      <p>
        <strong>Drag files here</strong> or
      </p>
      <label className={`button secondary${disabled ? " disabled" : ""}`}>
        Choose files
        <input
          ref={input}
          type="file"
          multiple
          className="visually-hidden"
          disabled={disabled}
          accept={destination.allowedExtensions.map((e) => `.${e}`).join(",")}
          onChange={(event) => {
            const files = Array.from(event.target.files ?? []);
            if (input.current) input.current.value = "";
            if (files.length > 0) onFiles(files);
          }}
        />
      </label>
    </div>
  );
}
