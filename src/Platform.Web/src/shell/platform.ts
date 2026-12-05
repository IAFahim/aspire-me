export interface Me {
  account: string;
  operator: boolean;
  kind: string;
  roles: string[];
}

export interface HiddenModule {
  module: string;
  reason: string;
  source: string;
}

export interface PlatformView {
  me: Me;
  modules: string[];
  hidden: HiddenModule[];
  directory: boolean;
  environment: string;
}

const directoryKey = "plat.directory";

export function rememberDirectory(present: boolean): void {
  try {
    localStorage.setItem(directoryKey, present ? "true" : "false");
  } catch {
    return;
  }
}

export function directoryKnown(): boolean {
  try {
    return localStorage.getItem(directoryKey) === "true";
  } catch {
    return false;
  }
}
