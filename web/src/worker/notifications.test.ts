import { describe, expect, it } from 'vitest'
import { noticeOf, targetOf } from './notifications'

const origin = 'https://cloud.example.org'

describe('noticeOf', () => {
  it('reads the title, body, tag and address the server sent', () => {
    expect(noticeOf('{"title":"Message from ana","body":"Hello","url":"/#/chat","tag":"chat-1"}')).toEqual({
      title: 'Message from ana',
      body: 'Hello',
      url: '/#/chat',
      tag: 'chat-1',
    })
  })

  it('gives a plain notice for a payload it cannot read', () => {
    for (const text of ['not json', '[]', '{"title":3}', 'null', '']) {
      expect(noticeOf(text)).toEqual({ title: 'Tidhold', body: '', url: '/', tag: 'tidhold' })
    }
  })

  it('cuts a title or body longer than a notification can show', () => {
    const notice = noticeOf(JSON.stringify({ title: 'a'.repeat(500), body: 'b'.repeat(5000), url: '/', tag: 't' }))
    expect(notice.title.length).toBeLessThanOrEqual(200)
    expect(notice.body.length).toBeLessThanOrEqual(1000)
  })
})

describe('targetOf', () => {
  it('opens an address of the app itself', () => {
    expect(targetOf('/#/chat', origin)).toBe('https://cloud.example.org/#/chat')
  })

  it('never opens another site, whatever the payload says', () => {
    for (const url of ['https://evil.example/', '//evil.example/x', 'javascript:alert(1)', 'data:text/html,x', '/\\evil.example']) {
      expect(targetOf(url, origin)).toBe('https://cloud.example.org/')
    }
  })
})
