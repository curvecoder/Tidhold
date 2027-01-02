import { describe, expect, it, vi } from 'vitest'
import { Chat, filterPeople, noticeOf, type ChatApi, type EventStream } from './chat.svelte'
import type { ChatMessage, ChatPerson, ConversationSummary, LeftConversation } from './contracts'

const ana = '11111111-1111-1111-1111-111111111111'
const team = '22222222-2222-2222-2222-222222222222'

function message(id: number, conversationId: string, text: string, mine = false): ChatMessage {
  return { id, conversationId, authorName: mine ? 'me' : 'ana', text, sentAt: '2026-12-21T10:00:00Z', mine, kind: 'text', subjectName: null, aboutMe: false }
}

function notice(id: number, conversationId: string, kind: ChatMessage['kind'], fields: Partial<ChatMessage> = {}): ChatMessage {
  return { ...message(id, conversationId, ''), kind, ...fields }
}

function summary(id: string, unread: number, last?: ChatMessage): ConversationSummary {
  return { id, title: null, members: [{ id: 'u', displayName: 'ana', presence: null, isService: false }], lastMessage: last ?? null, unread, isGroup: true, isCreator: false }
}

class FakeStream implements EventStream {
  readonly listeners = new Map<string, (event: MessageEvent<string>) => void>()
  closed = false
  readyState = 1

  addEventListener(name: string, listener: (event: MessageEvent<string>) => void) {
    this.listeners.set(name, listener)
  }

  close() {
    this.closed = true
  }

  emit(name: string, data = '') {
    this.listeners.get(name)?.(new MessageEvent(name, { data }))
  }
}

function scriptedApi(
  conversations: ConversationSummary[],
  pages: Record<string, { messages: ChatMessage[]; hasMore: boolean }> = {},
  left: LeftConversation[] = [],
  hidden: ConversationSummary[] = [],
) {
  const posted: string[] = []
  const api: ChatApi = {
    get: vi.fn((path: string) => {
      if (path === '/api/chat/conversations') {
        return Promise.resolve(conversations)
      }

      if (path === '/api/chat/conversations/left') {
        return Promise.resolve(left)
      }

      if (path === '/api/chat/conversations/hidden') {
        return Promise.resolve(hidden)
      }

      const page = Object.entries(pages).find(([prefix]) => path.startsWith(prefix))
      return Promise.resolve(page?.[1] ?? { messages: [], hasMore: false })
    }) as ChatApi['get'],
    post: vi.fn((path: string) => {
      posted.push(path)
      return Promise.resolve(message(99, ana, 'sent', true))
    }) as ChatApi['post'],
  }
  return { api, posted }
}

describe('Chat', () => {
  it('open_WhenTheFirstStreamWasRefused_ReadsTheListAgainOnceItIsAccepted', async () => {
    const { api } = scriptedApi([summary(ana, 0)])
    const streams: FakeStream[] = []
    const chat = new Chat(api, () => (streams.push(new FakeStream()), streams[streams.length - 1]), () => Promise.resolve())
    await chat.start()
    streams[0].readyState = 2
    streams[0].emit('error')
    await vi.waitFor(() => expect(streams).toHaveLength(2))
    vi.mocked(api.get).mockClear()

    streams[1].emit('open')

    await vi.waitFor(() => expect(api.get).toHaveBeenCalledWith('/api/chat/conversations'))
  })

  it('reconnect_WhenEarlierMessagesWereLoaded_KeepsThem', async () => {
    const page = [message(5, ana, 'five'), message(6, ana, 'six')]
    const { api } = scriptedApi([summary(ana, 0)], { [`/api/chat/conversations/${ana}/messages`]: { messages: page, hasMore: true } })
    const stream = new FakeStream()
    const chat = new Chat(api, () => stream)
    await chat.start()
    stream.emit('open')
    await chat.open(ana)
    chat.messages = [message(1, ana, 'one'), message(4, ana, 'four'), ...chat.messages]
    chat.hasMore = false

    stream.emit('open')
    await vi.waitFor(() => expect(vi.mocked(api.get).mock.calls.filter(([path]) => path.endsWith('/messages'))).toHaveLength(2))
    await Promise.resolve()

    expect(chat.messages.map((entry) => entry.id)).toEqual([1, 4, 5, 6])
    expect(chat.hasMore).toBe(false)
  })

  it('receive_WhenTheOpenConversationIsHidden_ShowsTheMessage', async () => {
    const { api } = scriptedApi([], {}, [], [summary(ana, 0)])
    const stream = new FakeStream()
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.open(ana)

    stream.emit('message', JSON.stringify(message(7, ana, 'still there')))

    expect(chat.messages.map((entry) => entry.text)).toEqual(['still there'])
  })

  it('start_WhenConversationsHaveUnreadMessages_CountsThemAll', async () => {
    const { api } = scriptedApi([summary(ana, 2), summary(team, 3)])
    const chat = new Chat(api, () => new FakeStream())

    await chat.start()

    expect(chat.unread).toBe(5)
  })

  it('stream_WhenAMessageArrivesForAClosedConversation_RaisesItsUnreadAndPutsItFirst', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(team, 0), summary(ana, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()

    stream.emit('message', JSON.stringify(message(5, ana, 'hello')))

    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([ana, team])
    expect(chat.conversations[0]?.unread).toBe(1)
    expect(chat.conversations[0]?.lastMessage?.text).toBe('hello')
    expect(chat.unread).toBe(1)
  })

  it('stream_WhenAMessageArrivesForTheOpenConversation_ShowsItAndMarksItRead', async () => {
    const stream = new FakeStream()
    const { api, posted } = scriptedApi([summary(ana, 0)], { [`/api/chat/conversations/${ana}/messages`]: { messages: [message(1, ana, 'first')], hasMore: false } })
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.open(ana)

    stream.emit('message', JSON.stringify(message(2, ana, 'second')))
    await Promise.resolve()

    expect(chat.messages.map((entry) => entry.text)).toEqual(['first', 'second'])
    expect(chat.unread).toBe(0)
    expect(posted).toContain(`/api/chat/conversations/${ana}/read`)
  })

  it('stream_WhenTheSameMessageArrivesTwice_ShowsItOnce', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.open(ana)

    await chat.send('sent')
    stream.emit('message', JSON.stringify(message(99, ana, 'sent', true)))

    expect(chat.messages.map((entry) => entry.id)).toEqual([99])
  })

  it('hide_WhenTheConversationIsOpen_AsksTheServerClosesItAndTakesItOffTheList', async () => {
    const { api, posted } = scriptedApi([summary(ana, 0), summary(team, 0)])
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)

    await chat.hide(ana)

    expect(posted).toContain(`/api/chat/conversations/${ana}/hide`)
    expect(chat.openId).toBeUndefined()
    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([team])
  })

  it('hide_WhenTheReaderHidesAConversation_ReadsTheHiddenOnes', async () => {
    const { api } = scriptedApi([summary(team, 0)], {}, [], [summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())

    await chat.hide(ana)

    expect(chat.hidden.map((conversation) => conversation.id)).toEqual([ana])
  })

  // The server shows a hidden conversation again at its next message: one still on its way would undo the choice.
  it('hide_WhenAMessageIsStillBeingSent_WaitsForItFirst', async () => {
    const { api, posted } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)
    let answer: (message: ChatMessage) => void = () => undefined
    vi.mocked(api.post).mockImplementationOnce(() => new Promise<ChatMessage>((done) => (answer = done)))
    const sent = chat.send('sent')

    const hidden = chat.hide(ana)
    await Promise.resolve()
    expect(posted).not.toContain(`/api/chat/conversations/${ana}/hide`)
    answer(message(99, ana, 'sent', true))
    await Promise.all([sent, hidden])

    expect(posted).toContain(`/api/chat/conversations/${ana}/hide`)
    expect(chat.conversations).toEqual([])
  })

  it('hide_WhenTheFirstOfTwoMessagesIsStillBeingSent_WaitsForBoth', async () => {
    const { api, posted } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)
    let answer: (message: ChatMessage) => void = () => undefined
    vi.mocked(api.post).mockImplementationOnce(() => new Promise<ChatMessage>((done) => (answer = done)))
    const first = chat.send('first')
    await chat.send('second')

    const hidden = chat.hide(ana)
    await new Promise((done) => setTimeout(done))
    expect(posted).not.toContain(`/api/chat/conversations/${ana}/hide`)
    answer(message(98, ana, 'first', true))
    await Promise.all([first, hidden])

    expect(posted).toContain(`/api/chat/conversations/${ana}/hide`)
  })

  it('hide_WhenTheMessageBeingSentIsRefused_HidesAllTheSame', async () => {
    const { api, posted } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)
    vi.mocked(api.post).mockImplementationOnce(() => Promise.reject(new Error('refused')))
    const sent = chat.send('sent')

    await Promise.all([expect(sent).rejects.toThrow('refused'), chat.hide(ana)])

    expect(posted).toContain(`/api/chat/conversations/${ana}/hide`)
  })

  it('stream_WhenTheLastMessageOfAHiddenConversationArrivesLate_KeepsItHidden', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(team, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    chat.hidden = [{ ...summary(ana, 0), lastMessage: message(5, ana, 'sent', true) }]

    stream.emit('message', JSON.stringify(message(5, ana, 'sent', true)))

    expect(chat.hidden.map((conversation) => conversation.id)).toEqual([ana])
  })

  it('show_WhenTheReaderShowsAHiddenConversation_AsksTheServerAndPutsItBackInTheList', async () => {
    const { api, posted } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())
    chat.hidden = [summary(ana, 0)]

    await chat.show(ana)

    expect(posted).toContain(`/api/chat/conversations/${ana}/show`)
    expect(chat.hidden).toEqual([])
    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([ana])
  })

  it('stream_WhenAMessageArrivesForAHiddenConversation_TakesItOffTheHiddenOnes', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(team, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    chat.hidden = [summary(ana, 0)]

    stream.emit('message', JSON.stringify(message(5, ana, 'back')))

    expect(chat.hidden).toEqual([])
  })

  it('stream_WhenAMessageArrivesForAHiddenConversationOnTheScreen_MarksItRead', async () => {
    const stream = new FakeStream()
    const { api, posted } = scriptedApi([summary(team, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.open(ana)
    posted.length = 0

    stream.emit('message', JSON.stringify(message(5, ana, 'back')))
    await Promise.resolve()

    expect(posted).toContain(`/api/chat/conversations/${ana}/read`)
  })

  it('stream_WhenAMessageArrivesForAHiddenConversation_ReadsTheListAgain', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(ana, 0), summary(team, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.hide(ana)

    stream.emit('message', JSON.stringify(message(7, ana, 'back')))
    await Promise.resolve()

    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([ana, team])
  })

  it('open_WhenTheConversationHadUnreadMessages_MarksItRead', async () => {
    const { api, posted } = scriptedApi([summary(ana, 4)])
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()

    await chat.open(ana)

    expect(chat.unread).toBe(0)
    expect(posted).toEqual([`/api/chat/conversations/${ana}/read`])
  })

  it('loadEarlier_WhenThereAreOlderMessages_AsksBeforeTheOldestAndPutsThemFirst', async () => {
    const { api } = scriptedApi([summary(ana, 0)], {
      [`/api/chat/conversations/${ana}/messages?before=3`]: { messages: [message(1, ana, 'one'), message(2, ana, 'two')], hasMore: false },
      [`/api/chat/conversations/${ana}/messages`]: { messages: [message(3, ana, 'three')], hasMore: true },
    })
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)

    await chat.loadEarlier()

    expect(chat.messages.map((entry) => entry.text)).toEqual(['one', 'two', 'three'])
    expect(chat.hasMore).toBe(false)
  })

  it('loadEarlier_WhenAskedTwiceAtOnce_ReadsThePageOnce', async () => {
    const { api } = scriptedApi([summary(ana, 0)], {
      [`/api/chat/conversations/${ana}/messages?before=5`]: { messages: [message(4, ana, 'older')], hasMore: false },
      [`/api/chat/conversations/${ana}/messages`]: { messages: [message(5, ana, 'newer')], hasMore: true },
    })
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)

    await Promise.all([chat.loadEarlier(), chat.loadEarlier()])

    expect(chat.messages.map((entry) => entry.id)).toEqual([4, 5])
  })

  it('open_WhenAnotherConversationWasOpen_ShowsNothingOfItWhileTheNewOneLoads', async () => {
    const { api } = scriptedApi([summary(ana, 0), summary(team, 0)], {
      [`/api/chat/conversations/${ana}/messages`]: { messages: [message(5, ana, 'for ana')], hasMore: true },
    })
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)

    const opening = chat.open(team)

    expect(chat.messages).toEqual([])
    expect(chat.hasMore).toBe(false)
    await opening
  })

  it('stream_WhenMarkingAMessageReadFails_ReportsItWithoutAnUnhandledRejection', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.open(ana)
    api.post = vi.fn(() => Promise.reject(new TypeError('down'))) as ChatApi['post']
    const warning = vi.spyOn(console, 'warn').mockImplementation(() => undefined)

    stream.emit('message', JSON.stringify(message(6, ana, 'hello')))

    await vi.waitFor(() => expect(warning).toHaveBeenCalledOnce())
    warning.mockRestore()
  })

  it('stream_WhenItReconnects_ReloadsTheListToCatchMissedMessages', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()

    stream.emit('open')
    stream.emit('open')
    await Promise.resolve()

    expect(vi.mocked(api.get).mock.calls.filter(([path]) => path === '/api/chat/conversations')).toHaveLength(2)
  })

  it('stop_WhenCalled_ClosesTheStreamAndForgetsTheConversations', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(ana, 2)])
    const chat = new Chat(api, () => stream)
    await chat.start()

    chat.stop()

    expect(stream.closed).toBe(true)
    expect(chat.conversations).toEqual([])
    expect(chat.unread).toBe(0)
  })
})

describe('Chat when the stream fails', () => {
  it('stream_WhenTheServerRefusesIt_ShowsAnErrorAndOpensItAgainLater', async () => {
    const streams: FakeStream[] = []
    const waits: number[] = []
    let resume = () => undefined as void
    const { api } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(
      api,
      () => {
        const stream = new FakeStream()
        streams.push(stream)
        return stream
      },
      (milliseconds) => {
        waits.push(milliseconds)
        return new Promise<void>((done) => (resume = done))
      },
    )
    await chat.start()

    streams[0]!.readyState = 2
    streams[0]!.emit('error')
    expect(chat.streamError).toBe(true)
    resume()
    await vi.waitFor(() => expect(streams).toHaveLength(2))

    expect(waits).toHaveLength(1)
    streams[1]!.emit('open')
    expect(chat.streamError).toBe(false)
  })

  it('stream_WhenTheBrowserIsReconnectingByItself_DoesNotOpenAnother', async () => {
    const streams: FakeStream[] = []
    const { api } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => {
      const stream = new FakeStream()
      streams.push(stream)
      return stream
    }, () => Promise.resolve())
    await chat.start()

    streams[0]!.readyState = 0
    streams[0]!.emit('error')
    await Promise.resolve()

    expect(streams).toHaveLength(1)
    expect(chat.streamError).toBe(false)
  })
})

describe('conversationName', () => {
  it('conversationName_WhenItHasATitle_ReturnsTheTitleElseTheMembers', async () => {
    const { conversationName } = await import('./chat.svelte')
    expect(conversationName({ ...summary(ana, 0), title: 'Family' })).toBe('Family')
    expect(conversationName({ ...summary(ana, 0), members: [{ id: 'a', displayName: 'Bob', presence: null, isService: false }, { id: 'b', displayName: 'Ana', presence: 'online', isService: false }] })).toBe('Bob, Ana')
  })
})

describe('Chat in a group conversation', () => {
  it('stream_WhenItComesBackWithoutAnAnswer_KeepsTheMessagesOnScreen', async () => {
    const { api } = scriptedApi([summary(ana, 0)], { [`/api/chat/conversations/${ana}`]: { messages: [message(1, ana, 'hello')], hasMore: false } })
    const stream = new FakeStream()
    const chat = new Chat(api, () => stream)
    await chat.start()
    stream.emit('open')
    await chat.open(ana)
    vi.mocked(api.get).mockImplementation(((path: string) =>
      path.endsWith('/conversations') ? Promise.resolve([summary(ana, 0)]) : Promise.reject(new Error('offline'))) as ChatApi['get'])
    const warned = vi.spyOn(console, 'warn').mockImplementation(() => undefined)

    stream.emit('open')
    await vi.waitFor(() => expect(warned).toHaveBeenCalled())

    expect(chat.messages.map((entry) => entry.text)).toEqual(['hello'])
  })

  it('leave_WhenTheReaderLeaves_TakesTheConversationOffTheListAndReadsTheLeftOnes', async () => {
    const left: LeftConversation = { id: ana, title: 'Trip', members: [], leftAt: '2026-12-21T10:00:00Z' }
    const { api, posted } = scriptedApi([summary(ana, 0), summary(team, 0)], {}, [left])
    const chat = new Chat(api, () => new FakeStream())
    await chat.start()
    await chat.open(ana)

    await chat.leave(ana)

    expect(posted).toContain(`/api/chat/conversations/${ana}/leave`)
    expect(chat.openId).toBeUndefined()
    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([team])
    expect(chat.left.map((conversation) => conversation.id)).toEqual([ana])
  })

  it('rejoin_WhenTheReaderComesBack_ReadsBothListsAgain', async () => {
    const { api, posted } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())
    chat.left = [{ id: ana, title: 'Trip', members: [], leftAt: null }]

    await chat.rejoin(ana)

    expect(posted).toContain(`/api/chat/conversations/${ana}/rejoin`)
    expect(chat.left).toEqual([])
    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([ana])
  })

  it('remove_WhenTheCreatorRemovesSomeone_AsksTheServerForThatMember', async () => {
    const { api, posted } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())

    await chat.remove(ana, 'bob-id')

    expect(posted).toContain(`/api/chat/conversations/${ana}/members/bob-id/remove`)
  })

  it('invite_WhenPeopleAndGroupsAreChosen_SendsThemAndReadsTheListAgain', async () => {
    const { api } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => new FakeStream())

    await chat.invite(ana, { userIds: ['bob-id'], groupIds: ['family-id'] })

    expect(vi.mocked(api.post)).toHaveBeenCalledWith(`/api/chat/conversations/${ana}/members`, { userIds: ['bob-id'], groupIds: ['family-id'] })
    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([ana])
  })

  it('stream_WhenANoticeSaysTheReaderWasRemoved_TakesTheConversationOffAndClosesIt', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(ana, 0), summary(team, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.open(ana)

    stream.emit('message', JSON.stringify(notice(8, ana, 'removed', { subjectName: 'me', aboutMe: true })))

    expect(chat.openId).toBeUndefined()
    expect(chat.conversations.map((conversation) => conversation.id)).toEqual([team])
  })

  it('stream_WhenANoticeChangesTheMembersOfAKnownConversation_ShowsItAndReadsTheListAgain', async () => {
    const stream = new FakeStream()
    const { api } = scriptedApi([summary(ana, 0)])
    const chat = new Chat(api, () => stream)
    await chat.start()
    await chat.open(ana)

    stream.emit('message', JSON.stringify(notice(9, ana, 'invited', { subjectName: 'cleo' })))
    await Promise.resolve()

    expect(chat.messages.map((entry) => entry.kind)).toEqual(['invited'])
    expect(vi.mocked(api.get).mock.calls.filter(([path]) => path === '/api/chat/conversations')).toHaveLength(2)
  })
})

describe('noticeOf', () => {
  it.each([
    ['left', 'chat.notice.left', { name: 'ana' }],
    ['rejoined', 'chat.notice.rejoined', { name: 'ana' }],
    ['removed', 'chat.notice.removed', { name: 'ana', subject: 'bob' }],
    ['invited', 'chat.notice.invited', { name: 'ana', subject: 'bob' }],
  ] as const)('noticeOf_WhenTheKindIs%s_NamesThePeopleInvolved', (kind, key, values) => {
    expect(noticeOf(notice(1, ana, kind, { subjectName: 'bob' }))).toEqual({ key, values })
  })

  it('noticeOf_WhenAnAccountWasDeleted_LeavesItsNameEmptyForTheScreenToFill', () => {
    expect(noticeOf(notice(1, ana, 'removed', { authorName: null, subjectName: null }))).toEqual({ key: 'chat.notice.removed', values: { name: null, subject: null } })
  })

  it('noticeOf_WhenTheMessageIsWritten_ReturnsNothing', () => {
    expect(noticeOf(message(1, ana, 'hello'))).toBeUndefined()
  })
})

describe('filterPeople', () => {
  const people: ChatPerson[] = [
    { id: '1', displayName: 'Paul Martin', presence: 'online', isService: false },
    { id: '2', displayName: 'Léa Martin', presence: null, isService: false },
    { id: '3', displayName: 'Hélène Durand', presence: 'away', isService: false },
  ]

  it('filterPeople_WhenTheTextIsInTheName_KeepsThoseWhateverTheCaseAndAccents', () => {
    expect(filterPeople(people, 'lea').map((person) => person.id)).toEqual(['2'])
    expect(filterPeople(people, 'MARTIN').map((person) => person.id)).toEqual(['1', '2'])
    expect(filterPeople(people, 'helene').map((person) => person.id)).toEqual(['3'])
  })

  it('filterPeople_WhenTheTextIsEmpty_KeepsEveryone', () => {
    expect(filterPeople(people, '  ')).toHaveLength(3)
  })
})
