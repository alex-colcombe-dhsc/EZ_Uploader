export interface AppConfig {
  clientId: string;
  authority: string;
  scopes: string[];
}

export interface Destination {
  id: string;
  displayName: string;
  description: string | null;
  allowedExtensions: string[];
  maxSizeMb: number;
}

export interface UploadReceipt {
  destinationId: string;
  accountName: string;
  fileSystem: string;
  path: string;
  fileName: string;
  sizeBytes: number;
  sha256: string;
  uploadedAt: string;
}

export interface StoredFile {
  name: string;
  path: string;
  sizeBytes: number;
  lastModified: string;
}

export interface Me {
  name: string;
  roles: string[];
}
