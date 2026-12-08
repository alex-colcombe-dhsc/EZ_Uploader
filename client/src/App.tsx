import { useMemo } from "react";
import { InteractionStatus } from "@azure/msal-browser";
import { useIsAuthenticated, useMsal } from "@azure/msal-react";
import { createApi } from "./api";
import { Uploader } from "./components/Uploader";

export default function App({ scopes }: { scopes: string[] }) {
  const { instance, inProgress, accounts } = useMsal();
  const isAuthenticated = useIsAuthenticated();
  const api = useMemo(() => createApi(instance, scopes), [instance, scopes]);
  const account = instance.getActiveAccount() ?? accounts[0];

  return (
    <>
      <header className="masthead">
        <div className="masthead-inner">
          <span className="brand">Data uploader</span>
          {isAuthenticated && account && (
            <div className="who">
              <span>{account.name ?? account.username}</span>
              <button className="link" onClick={() => instance.logoutRedirect({ account })}>
                Sign out
              </button>
            </div>
          )}
        </div>
      </header>

      <main className="page">
        {isAuthenticated ? (
          <Uploader api={api} />
        ) : (
          <div className="card signin">
            <h1>Upload data to the landing zone</h1>
            <p>Sign in with your organisation account to see the places you can upload to.</p>
            <button
              className="primary"
              disabled={inProgress !== InteractionStatus.None}
              onClick={() => instance.loginRedirect({ scopes })}
            >
              {inProgress === InteractionStatus.None ? "Sign in" : "Signing in…"}
            </button>
          </div>
        )}
      </main>
    </>
  );
}
