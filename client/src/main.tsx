import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { EventType, PublicClientApplication, type AuthenticationResult } from "@azure/msal-browser";
import { MsalProvider } from "@azure/msal-react";
import { loadConfig } from "./api";
import App from "./App";
import "./styles.css";

const root = createRoot(document.getElementById("root")!);

async function start() {
  const config = await loadConfig();

  const msal = new PublicClientApplication({
    auth: {
      clientId: config.clientId,
      authority: config.authority,
      redirectUri: window.location.origin,
      postLogoutRedirectUri: window.location.origin,
    },
    cache: { cacheLocation: "sessionStorage" },
  });

  await msal.initialize();
  const redirect = await msal.handleRedirectPromise();
  msal.setActiveAccount(redirect?.account ?? msal.getActiveAccount() ?? msal.getAllAccounts()[0] ?? null);
  msal.addEventCallback((event) => {
    if (event.eventType === EventType.LOGIN_SUCCESS && event.payload) {
      msal.setActiveAccount((event.payload as AuthenticationResult).account);
    }
  });

  root.render(
    <StrictMode>
      <MsalProvider instance={msal}>
        <App scopes={config.scopes} />
      </MsalProvider>
    </StrictMode>,
  );
}

start().catch((error: unknown) => {
  root.render(
    <main className="page">
      <div className="card error" role="alert">
        <h1>The uploader couldn't start</h1>
        <p>{error instanceof Error ? error.message : String(error)}</p>
      </div>
    </main>,
  );
});
