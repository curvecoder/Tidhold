import { describe, expect, it, vi } from 'vitest'
import { ApiClient, ApiError, antiforgeryHeader, apiPath, describeError } from './api'
import { useLanguage } from './i18n.svelte'

function jsonResponse(status: number, body: unknown, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': contentType } })
}

describe('ApiClient', () => {
  it('get_WhenTheSessionHasEnded_TellsTheApplication', async () => {
    const client = new ApiClient(vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 401 })))
    client.onSignedOut = vi.fn()

    await expect(client.get('/api/files')).rejects.toMatchObject({ status: 401 })

    expect(client.onSignedOut).toHaveBeenCalledOnce()
  })

  it('state_WhenCalled_KeepsTheAntiforgeryTokenForLaterWrites', async () => {
    const fetcher = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(jsonResponse(200, { antiforgeryToken: 'token-1', setupRequired: false, user: null }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
    const client = new ApiClient(fetcher)

    await client.state()
    await client.post('/api/auth/sign-out')

    const headers = fetcher.mock.calls[1][1]?.headers as Record<string, string>
    expect(headers[antiforgeryHeader]).toBe('token-1')
  })

  it('get_WhenCalled_AsksForTheLanguageOfTheInterface', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(200, []))
    const client = new ApiClient(fetcher)
    useLanguage('fr')

    await client.get('/api/account/groups')

    const headers = fetcher.mock.calls[0][1]?.headers as Record<string, string>
    useLanguage('en')
    expect(headers['Accept-Language']).toBe('fr')
  })

  it('get_WhenTheRequestIsRead_SendsNoAntiforgeryToken', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(200, []))
    const client = new ApiClient(fetcher)

    await client.get('/api/account/groups')

    const headers = fetcher.mock.calls[0][1]?.headers as Record<string, string>
    expect(headers[antiforgeryHeader]).toBeUndefined()
  })

  it('post_WhenABodyIsGiven_SendsItAsJson', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(200, { result: 'signed-in' }))
    const client = new ApiClient(fetcher)

    const response = await client.post<{ result: string }>('/api/auth/sign-in', { userName: 'ana' })

    const init = fetcher.mock.calls[0][1]
    expect(init?.method).toBe('POST')
    expect(init?.body).toBe('{"userName":"ana"}')
    expect((init?.headers as Record<string, string>)['Content-Type']).toBe('application/json')
    expect(response.result).toBe('signed-in')
  })

  it('postFile_WhenAFileIsGiven_SendsItsBytesWithTheAntiforgeryToken', async () => {
    const fetcher = vi.fn<typeof fetch>()
    fetcher.mockResolvedValueOnce(jsonResponse(200, { antiforgeryToken: 'token-1' }))
    fetcher.mockResolvedValueOnce(jsonResponse(200, { imported: 3 }))
    const client = new ApiClient(fetcher)
    await client.state()
    const file = new Blob(['BEGIN:VCARD'], { type: 'text/vcard' })

    const report = await client.postFile<{ imported: number }>('/api/collections/1/import', file)

    const init = fetcher.mock.calls[1][1]
    expect(init?.method).toBe('POST')
    expect(init?.body).toBe(file)
    expect((init?.headers as Record<string, string>)[antiforgeryHeader]).toBe('token-1')
    expect((init?.headers as Record<string, string>)['Content-Type']).toBe('application/octet-stream')
    expect(report.imported).toBe(3)
  })

  it('postFile_WhenTheServerRefuses_ThrowsAnApiErrorWithItsTitle', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(413, { title: 'Too large.' }))
    const client = new ApiClient(fetcher)

    await expect(client.postFile('/api/collections/1/import', new Blob(['x']))).rejects.toThrow('Too large.')
  })

  it('delete_WhenTheServerAnswersNoContent_ReturnsUndefined', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 204 }))
    const client = new ApiClient(fetcher)

    const response = await client.delete('/api/admin/groups/1')

    expect(response).toBeUndefined()
    expect(fetcher.mock.calls[0][1]?.method).toBe('DELETE')
  })

  it('put_WhenABodyIsGiven_SendsItAsJson', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 204 }))
    const client = new ApiClient(fetcher)

    await client.put('/api/shares/1/grants', { kind: 'user' })

    expect(fetcher.mock.calls[0][1]?.body).toBe('{"kind":"user"}')
  })

  it('put_WhenCalled_SendsAPutRequest', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 204 }))
    const client = new ApiClient(fetcher)

    await client.put('/api/admin/groups/1/members/2')

    expect(fetcher.mock.calls[0][1]?.method).toBe('PUT')
  })

  it('post_WhenTheServerAnswersAProblem_ThrowsAnApiErrorWithItsDetail', async () => {
    const fetcher = vi
      .fn<typeof fetch>()
      .mockResolvedValue(jsonResponse(409, { status: 409, detail: 'Another group already has this name.' }, 'application/problem+json'))
    const client = new ApiClient(fetcher)

    const error = await client.post('/api/admin/groups', { name: 'x' }).catch((caught: unknown) => caught)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).status).toBe(409)
    expect((error as ApiError).message).toBe('Another group already has this name.')
  })

  it('post_WhenTheErrorBodyIsNotJson_ThrowsAnApiErrorWithTheStatus', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(new Response('', { status: 403 }))
    const client = new ApiClient(fetcher)

    const error = await client.post('/api/admin/groups').catch((caught: unknown) => caught)

    expect((error as ApiError).status).toBe(403)
    expect((error as ApiError).message).toBe('The server refused the request (403).')
  })
})

describe('ApiClient for the text editor', () => {
  it('readFile_WhenTheServerSendsATag_ReturnsTheBytesAndTheTag', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(new Response('abc', { status: 200, headers: { ETag: '"1-3"' } }))
    const client = new ApiClient(fetcher)

    const file = await client.readFile('notes.txt', 'share-1')

    expect(fetcher.mock.calls[0][0]).toBe('/api/files/content?path=notes.txt&share=share-1')
    expect(new TextDecoder().decode(file.bytes)).toBe('abc')
    expect(file.etag).toBe('"1-3"')
  })

  it('readFile_WhenTheServerRefuses_ThrowsAnApiError', async () => {
    const client = new ApiClient(vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(404, { title: 'This file does not exist.' })))

    const error = await client.readFile('notes.txt').catch((caught: unknown) => caught)

    expect((error as ApiError).status).toBe(404)
  })

  it('save_WhenATagIsGiven_SendsItAsIfMatchAndReturnsTheNewTag', async () => {
    const uploader = vi.fn().mockResolvedValue({ status: 201, body: '{"name":"notes.txt","isFolder":false,"size":3,"modifiedAt":"2026-12-22T10:00:00Z"}', etag: '"2-3"' })
    const client = new ApiClient(vi.fn<typeof fetch>(), uploader)

    const tag = await client.save('notes.txt', new Blob(['abc']), '"1-3"')

    const request = uploader.mock.calls[0][0] as { url: string; headers: Record<string, string> }
    expect(request.url).toBe('/api/files/content?path=notes.txt&overwrite=true')
    expect(request.headers['If-Match']).toBe('"1-3"')
    expect(tag).toBe('"2-3"')
  })

  it('save_WhenTheFileChangedSinceItWasRead_ThrowsAnApiErrorWith412', async () => {
    const client = new ApiClient(vi.fn<typeof fetch>(), () => Promise.resolve({ status: 412, body: '{"title":"The file changed since it was read."}' }))

    const error = await client.save('notes.txt', new Blob(['abc']), '"1-3"').catch((caught: unknown) => caught)

    expect((error as ApiError).status).toBe(412)
  })

  it('create_WhenCalled_AsksTheServerNeverToReplaceAFile', async () => {
    const uploader = vi.fn().mockResolvedValue({ status: 201, body: '{"name":"notes.txt","isFolder":false,"size":0,"modifiedAt":"2026-12-22T10:00:00Z"}' })
    const client = new ApiClient(vi.fn<typeof fetch>(), uploader)

    const entry = await client.create('docs/notes.txt', new Blob([]), 'share-1')

    const request = uploader.mock.calls[0][0] as { url: string; headers: Record<string, string> }
    expect(request.url).toBe('/api/files/content?path=docs%2Fnotes.txt&share=share-1')
    expect(request.headers['If-None-Match']).toBe('*')
    expect(entry.name).toBe('notes.txt')
  })
})

describe('describeError', () => {
  it('describeError_WhenTheProblemHasFieldErrors_ListsThem', () => {
    const error = new ApiError(400, { title: 'One or more validation errors occurred.', errors: { name: ['Give the group a name.'], other: ['Second.'] } })

    expect(describeError(error)).toBe('Give the group a name. Second.')
  })

  it('describeError_WhenTheServerIsUnreachable_SaysSo', () => {
    expect(describeError(new TypeError('Failed to fetch'))).toBe('The server cannot be reached. Check your connection and try again.')
  })

  it('describeError_WhenTheProblemHasOnlyATitle_UsesIt', () => {
    expect(describeError(new ApiError(401, { title: 'Sign-in failed' }))).toBe('Sign-in failed')
  })
})

describe('describeError for the browser', () => {
  it('describeError_WhenThePasskeyPromptIsCancelled_SaysSo', () => {
    expect(describeError(new DOMException('The operation either timed out or was not allowed.', 'NotAllowedError'))).toBe(
      'The passkey request was cancelled or timed out.',
    )
  })

  it('describeError_WhenTheAuthenticatorHoldsTheKeyAlready_SaysSo', () => {
    expect(describeError(new DOMException('excluded', 'InvalidStateError'))).toBe('This authenticator already holds a passkey for this account.')
  })

  it('describeError_WhenAnotherErrorHappensInTheBrowser_ShowsItsMessage', () => {
    expect(describeError(new Error('No passkey was selected.'))).toBe('No passkey was selected.')
  })
})

describe('apiPath', () => {
  it('apiPath_WhenASegmentHoldsReservedCharacters_EncodesIt', () => {
    expect(apiPath('admin', 'groups', '../users', 'a b')).toBe('/api/admin/groups/..%2Fusers/a%20b')
  })
})

describe('ApiError.retryAfter', () => {
  it('post_WhenTheServerAnswers429_KeepsTheSecondsOfRetryAfter', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(new Response('{}', { status: 429, headers: { 'Retry-After': '60' } }))
    const client = new ApiClient(fetcher)

    const error = await client.post('/api/files/folders', {}).catch((caught: unknown) => caught)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).retryAfter).toBe(60)
  })

  it('upload_WhenTheServerAnswers429_KeepsTheSecondsOfRetryAfter', async () => {
    const client = new ApiClient(vi.fn<typeof fetch>(), () => Promise.resolve({ status: 429, body: '{}', retryAfter: '30' }))

    const error = await client.upload('a.txt', new Blob(['x'])).catch((caught: unknown) => caught)

    expect((error as ApiError).retryAfter).toBe(30)
  })

  it('post_WhenRetryAfterIsNotANumberOfSeconds_LeavesItUnset', async () => {
    const fetcher = vi.fn<typeof fetch>().mockResolvedValue(new Response('{}', { status: 429, headers: { 'Retry-After': 'Wed, 21 Oct 2026 07:28:00 GMT' } }))
    const client = new ApiClient(fetcher)

    const error = await client.post('/api/files/folders', {}).catch((caught: unknown) => caught)

    expect((error as ApiError).retryAfter).toBeUndefined()
  })
})
