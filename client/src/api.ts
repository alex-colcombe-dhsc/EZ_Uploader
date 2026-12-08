import { InteractionRequiredAuthError, type IPublicClientApplication } from "@azure/msal-browser";
import type { AppConfig, Destination, Me, StoredFile, UploadReceipt } from "./types";

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly title: string,
    detail?: string,
  ) {
    super(detail ?? title);
  }
}

export async function loadConfig(): Promise<AppConfig> {
  const response = await fetch("/config.json", { cache: "no-store" });
  if (!response.ok) throw new Error(`Couldn't load sign-in settings (${response.status}).`);
  return (await response.json()) as AppConfig;
}

async function toApiError(status: number, body: string): Promise<ApiError> {
  try {
    const problem = JSON.parse(body) as { title?: string; detail?: string };
    return new ApiError(status, problem.title ?? "Request failed", problem.detail);
  } catch {
    return new ApiError(status, status === 401 ? "Your session has expired" : "Request failed", body || undefined);
  }
}

export function createApi(msal: IPublicClientApplication, scopes: string[]) {
  async function token(): Promise<string> {
    const account = msal.getActiveAccount() ?? msal.getAllAccounts()[0];
    if (!account) throw new ApiError(401, "Not signed in");
    try {
      return (await msal.acquireTokenSilent({ scopes, account })).accessToken;
    } catch (error) {
      if (error instanceof InteractionRequiredAuthError) {
        await msal.acquireTokenRedirect({ scopes, account });
      }
      throw error;
    }
  }

  async function get<T>(path: string): Promise<T> {
    const response = await fetch(path, { headers: { Authorization: `Bearer ${await token()}` } });
    if (!response.ok) throw await toApiError(response.status, await response.text());
    return (await response.json()) as T;
  }

  return {
    me: () => get<Me>("/api/me"),
    destinations: () => get<Destination[]>("/api/destinations"),
    recentFiles: (destinationId: string) =>
      get<StoredFile[]>(`/api/destinations/${encodeURIComponent(destinationId)}/files`),

    /** XHR rather than fetch, because fetch can't report upload progress. */
    async upload(destinationId: string, file: File, onProgress: (fraction: number) => void): Promise<UploadReceipt> {
      const accessToken = await token();
      const form = new FormData();
      form.append("file", file, file.name);

      return new Promise<UploadReceipt>((resolve, reject) => {
        const xhr = new XMLHttpRequest();
        xhr.open("POST", `/api/destinations/${encodeURIComponent(destinationId)}/uploads`);
        xhr.setRequestHeader("Authorization", `Bearer ${accessToken}`);
        xhr.upload.onprogress = (event) => {
          if (event.lengthComputable) onProgress(event.loaded / event.total);
        };
        xhr.onload = async () => {
          if (xhr.status >= 200 && xhr.status < 300) resolve(JSON.parse(xhr.responseText) as UploadReceipt);
          else reject(await toApiError(xhr.status, xhr.responseText));
        };
        xhr.onerror = () => reject(new ApiError(0, "Network error", "The upload was interrupted. Check your connection and try again."));
        xhr.send(form);
      });
    },
  };
}

export type Api = ReturnType<typeof createApi>;
