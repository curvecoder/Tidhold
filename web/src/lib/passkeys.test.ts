import { describe, expect, it, vi } from 'vitest'
import { createPasskeyCredential, getPasskeyCredential, type WebAuthn } from './passkeys'

function fakeWebAuthn(credential: unknown): WebAuthn {
  return {
    parseCreationOptions: vi.fn((json) => ({ parsed: json }) as unknown as PublicKeyCredentialCreationOptions),
    parseRequestOptions: vi.fn((json) => ({ parsed: json }) as unknown as PublicKeyCredentialRequestOptions),
    create: vi.fn().mockResolvedValue(credential),
    get: vi.fn().mockResolvedValue(credential),
  }
}

describe('passkeys', () => {
  it('createPasskeyCredential_WhenTheAuthenticatorAnswers_ReturnsTheCredentialAsJson', async () => {
    const webAuthn = fakeWebAuthn({ toJSON: () => ({ id: 'credential-1' }) })

    const credential = await createPasskeyCredential({ challenge: 'c' }, webAuthn)

    expect(credential).toBe('{"id":"credential-1"}')
    expect(webAuthn.create).toHaveBeenCalledWith({ parsed: { challenge: 'c' } })
  })

  it('getPasskeyCredential_WhenTheAuthenticatorAnswers_ReturnsTheCredentialAsJson', async () => {
    const webAuthn = fakeWebAuthn({ toJSON: () => ({ id: 'credential-2' }) })

    const credential = await getPasskeyCredential({ challenge: 'c' }, webAuthn)

    expect(credential).toBe('{"id":"credential-2"}')
    expect(webAuthn.get).toHaveBeenCalledWith({ parsed: { challenge: 'c' } })
  })

  it('getPasskeyCredential_WhenTheUserCancels_ThrowsAnExplicitError', async () => {
    const webAuthn = fakeWebAuthn(null)

    await expect(getPasskeyCredential({}, webAuthn)).rejects.toThrow('No passkey was selected.')
  })
})
