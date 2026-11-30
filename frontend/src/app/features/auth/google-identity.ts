import { environment } from '../../../environments/environment';

type GoogleCredential = { credential: string };
type GoogleButtonOptions = {
  theme: 'outline';
  size: 'large';
  shape: 'pill';
  text: 'signin_with' | 'signup_with';
  width: number;
};

declare global {
  interface Window {
    google?: {
      accounts: {
        id: {
          initialize(options: { client_id: string; callback: (response: GoogleCredential) => void }): void;
          renderButton(element: HTMLElement, options: GoogleButtonOptions): void;
        };
      };
    };
  }
}

export function renderGoogleButton(
  element: HTMLElement,
  text: GoogleButtonOptions['text'],
  onCredential: (credential: string) => void,
): void {
  const clientId = environment.googleClientId;
  if (!clientId || clientId.startsWith('YOUR_')) return;

  let attempts = 0;
  const initialize = () => {
    const identity = window.google?.accounts.id;
    if (!identity) {
      if (attempts++ < 20) window.setTimeout(initialize, 150);
      return;
    }
    identity.initialize({ client_id: clientId, callback: ({ credential }) => onCredential(credential) });
    identity.renderButton(element, { theme: 'outline', size: 'large', shape: 'pill', text, width: Math.min(380, element.clientWidth || 380) });
  };
  initialize();
}
