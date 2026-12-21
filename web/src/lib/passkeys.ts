import { t } from './i18n.svelte'

/** The browser's WebAuthn calls, behind an interface so the conversion around them can be tested without a browser. */
export interface WebAuthn {
  parseCreationOptions(json: unknown): PublicKeyCredentialCreationOptions
  parseRequestOptions(json: unknown): PublicKeyCredentialRequestOptions
  create(options: PublicKeyCredentialCreationOptions): Promise<unknown>
  get(options: PublicKeyCredentialRequestOptions): Promise<unknown>
}

export const browserWebAuthn: WebAuthn = {
  parseCreationOptions: (json) => PublicKeyCredential.parseCreationOptionsFromJSON(json as PublicKeyCredentialCreationOptionsJSON),
  parseRequestOptions: (json) => PublicKeyCredential.parseRequestOptionsFromJSON(json as PublicKeyCredentialRequestOptionsJSON),
  create: (publicKey) => navigator.credentials.create({ publicKey }),
  get: (publicKey) => navigator.credentials.get({ publicKey }),
}

/** Whether this browser can create and use passkeys. */
export function passkeysSupported(): boolean {
  return typeof PublicKeyCredential !== 'undefined' && typeof PublicKeyCredential.parseCreationOptionsFromJSON === 'function'
}

/** Asks the authenticator for a new passkey and returns the credential in the JSON form the server reads. */
export async function createPasskeyCredential(options: unknown, webAuthn: WebAuthn = browserWebAuthn): Promise<string> {
  return serialize(await webAuthn.create(webAuthn.parseCreationOptions(options)))
}

/** Asks the authenticator to sign the server's challenge and returns the assertion in the JSON form the server reads. */
export async function getPasskeyCredential(options: unknown, webAuthn: WebAuthn = browserWebAuthn): Promise<string> {
  return serialize(await webAuthn.get(webAuthn.parseRequestOptions(options)))
}

function serialize(credential: unknown): string {
  if (credential === null || typeof credential !== 'object' || !('toJSON' in credential) || typeof credential.toJSON !== 'function') {
    throw new Error(t('passkeys.none-selected'))
  }

  return JSON.stringify(credential.toJSON())
}
