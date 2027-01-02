import type { ChatDirectory, ChatMessage, ChatPerson, ConversationSummary, LeftConversation, MessagePage } from './contracts'

/** Address of the stream of new messages (ADR 0026). */
export const chatEventsUrl = '/api/chat/events'

/** The part of the API client the chat uses. */
export interface ChatApi {
  get<T>(path: string): Promise<T>
  post<T = void>(path: string, body?: unknown): Promise<T>
}

/** The part of EventSource the chat uses, so tests can feed events. */
export interface EventStream {
  /** 0 while the browser connects or reconnects by itself, 2 once it has given up. */
  readonly readyState: number
  addEventListener(name: string, listener: (event: MessageEvent<string>) => void): void
  close(): void
}

/** EventSource's state once the browser gives up, after a refused stream (401, 429) it will not retry. */
const streamClosed = 2

/** Waits before opening a refused stream again, doubled after each refusal up to the last value. */
const retryDelays = [5_000, 10_000, 30_000, 60_000]

const wait = (milliseconds: number) => new Promise<void>((done) => setTimeout(done, milliseconds))

/** The name of a conversation: its title, or the other members. */
export function conversationName(conversation: ConversationSummary): string {
  return conversation.title ?? conversation.members.map((member) => member.displayName).join(', ')
}

/** A notice as the screen words it: the translation key and the names it holds, null for a deleted account. */
export interface Notice {
  key: string
  values: Record<string, string | null>
}

/** How the screen words a notice of a change of members, or undefined for a written message (ADR 0038). */
export function noticeOf(message: ChatMessage): Notice | undefined {
  switch (message.kind) {
    case 'left':
      return { key: 'chat.notice.left', values: { name: message.authorName } }
    case 'rejoined':
      return { key: 'chat.notice.rejoined', values: { name: message.authorName } }
    case 'removed':
      return { key: 'chat.notice.removed', values: { name: message.authorName, subject: message.subjectName } }
    case 'invited':
      return { key: 'chat.notice.invited', values: { name: message.authorName, subject: message.subjectName } }
    default:
      return undefined
  }
}

// Léa and Lea, or HÉLÈNE and helene, are the same name to someone typing in a filter.
const comparable = (text: string) => text.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLocaleLowerCase()

/** The people whose name holds the text, whatever its case and accents. */
export function filterPeople(people: ChatPerson[], text: string): ChatPerson[] {
  const wanted = comparable(text.trim())
  return wanted === '' ? people : people.filter((person) => comparable(person.displayName).includes(wanted))
}

const conversationsPath = '/api/chat/conversations'

function messagesPath(id: string): string {
  return `${conversationsPath}/${id}/messages`
}

/**
 * Conversations of the signed-in account, kept by the application so that the unread count stays right on every page.
 * New messages come from one stream of server-sent events. The browser opens it again when the server closes it.
 */
export class Chat {
  conversations = $state<ConversationSummary[]>([])
  /** Messages of the open conversation, oldest first. */
  messages = $state<ChatMessage[]>([])
  hasMore = $state(false)
  /** True while the stream of new messages is refused and waits to be opened again. */
  streamError = $state(false)
  openId = $state<string | undefined>(undefined)
  /** Group conversations the account left and may come back to. */
  left = $state<LeftConversation[]>([])
  /** Conversations the account hid, in which nobody wrote since. */
  hidden = $state<ConversationSummary[]>([])
  /** The people the account may write to, read when a list of them is shown. */
  directory = $state<ChatDirectory | null>(null)
  readonly unread = $derived(this.conversations.reduce((total, conversation) => total + conversation.unread, 0))

  #stream: EventStream | undefined
  #connected = false
  #refusals = 0
  /** The oldest message the page being read comes before, so that a second click reads nothing twice. */
  #earlierThan: number | undefined
  /** The messages on their way to the server, settled once all are answered or refused. */
  #sending: Promise<unknown> = Promise.resolve()

  constructor(
    private readonly api: ChatApi,
    private readonly openStream: (url: string) => EventStream,
    private readonly delay: (milliseconds: number) => Promise<void> = wait,
  ) {}

  async start(): Promise<void> {
    this.#connected = false
    this.#open()
    await this.reload()
  }

  stop() {
    this.#stream?.close()
    this.#stream = undefined
    this.streamError = false
    this.conversations = []
    this.messages = []
    this.openId = undefined
    this.hasMore = false
    this.left = []
    this.hidden = []
    this.directory = null
  }

  #open() {
    this.#stream?.close()
    const stream = this.openStream(chatEventsUrl)
    this.#stream = stream
    stream.addEventListener('message', (event) => this.#receive(JSON.parse(event.data) as ChatMessage))
    stream.addEventListener('open', () => {
      this.#refusals = 0
      this.streamError = false
      this.#inBackground(this.#reconnected())
    })
    stream.addEventListener('error', () => void this.#refused(stream))
  }

  // EventSource retries a dropped connection by itself, but gives up for good after a refusal such as an ended session or
  // too many open tabs: the chat then says so and opens the stream again later.
  async #refused(stream: EventStream): Promise<void> {
    if (stream.readyState !== streamClosed || this.#stream !== stream) {
      return
    }

    this.streamError = true
    // Nothing was told since: once the stream is accepted, the lists are read again, even if it never opened before.
    this.#connected = true
    const delay = retryDelays[Math.min(this.#refusals, retryDelays.length - 1)] ?? 0
    this.#refusals += 1
    await this.delay(delay)
    if (this.#stream === stream) {
      this.#open()
    }
  }

  async reload(): Promise<void> {
    this.conversations = await this.api.get<ConversationSummary[]>(conversationsPath)
  }

  async open(id: string): Promise<void> {
    // The stream coming back reads the open conversation again: what is on screen stays there until the answer.
    if (this.openId !== id) {
      this.openId = id
      this.messages = []
      this.hasMore = false
    }

    const page = await this.api.get<MessagePage>(messagesPath(id))
    if (this.openId !== id) {
      return
    }

    this.#showPage(page)
    await this.#markRead(id)
  }

  // Read again after a cut, the last page joins what is on screen: the older messages the reader loaded stay, and so does one
  // that arrived during the answer. When more than a page was missed, the page alone is shown, since a hole would hide them.
  #showPage(page: MessagePage) {
    const [first, last] = [page.messages[0]?.id, page.messages.at(-1)?.id]
    const joins = first !== undefined && this.messages.some((message) => message.id === first)
    const older = joins ? this.messages.filter((message) => message.id < first) : []
    const newer = this.messages.filter((message) => last === undefined || message.id > last)
    this.messages = [...older, ...page.messages, ...newer]
    this.hasMore = older.length > 0 ? this.hasMore : page.hasMore
  }

  close() {
    this.openId = undefined
    this.messages = []
    this.hasMore = false
  }

  async loadEarlier(): Promise<void> {
    const id = this.openId
    const oldest = this.messages[0]
    if (id === undefined || oldest === undefined || this.#earlierThan === oldest.id) {
      return
    }

    this.#earlierThan = oldest.id
    try {
      const page = await this.api.get<MessagePage>(`${messagesPath(id)}?before=${oldest.id}`)
      if (this.openId === id && this.messages[0]?.id === oldest.id) {
        this.messages = [...page.messages, ...this.messages]
        this.hasMore = page.hasMore
      }
    } finally {
      this.#earlierThan = undefined
    }
  }

  async send(text: string): Promise<void> {
    const id = this.openId
    if (id === undefined) {
      return
    }

    const answer = this.api.post<ChatMessage>(messagesPath(id), { text })
    this.#sending = Promise.allSettled([this.#sending, answer])
    this.#receive(await answer)
  }

  /** Starts a conversation, or finds the one already held with the same single person. */
  async create(request: { title?: string; userIds: string[]; groupIds: string[] }): Promise<ConversationSummary> {
    const created = await this.api.post<ConversationSummary>(conversationsPath, request)
    await this.reload()
    return created
  }

  async loadLeft(): Promise<void> {
    this.left = await this.api.get<LeftConversation[]>(`${conversationsPath}/left`)
  }

  /** Reads the people the account may write to, with their presence. */
  async loadDirectory(): Promise<void> {
    this.directory = await this.api.get<ChatDirectory>('/api/chat/people')
  }

  /** Leaves a group conversation. The others read a notice, and the account may come back from the left ones. */
  async leave(id: string): Promise<void> {
    await this.api.post(`${conversationsPath}/${id}/leave`)
    this.#drop(id)
    await this.loadLeft()
  }

  async rejoin(id: string): Promise<void> {
    await this.api.post(`${conversationsPath}/${id}/rejoin`)
    this.left = this.left.filter((conversation) => conversation.id !== id)
    await this.reload()
  }

  /** Removes a member. Only the creator may, and the person removed comes back only when invited again. */
  async remove(id: string, userId: string): Promise<void> {
    await this.api.post(`${conversationsPath}/${id}/members/${userId}/remove`)
    await this.reload()
  }

  /** Brings people, and the members of groups, into a group conversation. */
  async invite(id: string, request: { userIds: string[]; groupIds: string[] }): Promise<void> {
    await this.api.post(`${conversationsPath}/${id}/members`, request)
    await this.reload()
  }

  #drop(id: string) {
    if (this.openId === id) {
      this.close()
    }

    this.conversations = this.conversations.filter((conversation) => conversation.id !== id)
  }

  /** Takes the conversation off the list until its next message. The account stays in it (ADR 0036). */
  async hide(id: string): Promise<void> {
    // A message that reached the server after this choice would show the conversation again.
    await this.#sending
    await this.api.post(`${conversationsPath}/${id}/hide`)
    this.#drop(id)
    await this.loadHidden()
  }

  async loadHidden(): Promise<void> {
    this.hidden = await this.api.get<ConversationSummary[]>(`${conversationsPath}/hidden`)
  }

  /** Puts a hidden conversation back in the list without waiting for its next message. */
  async show(id: string): Promise<void> {
    await this.api.post(`${conversationsPath}/${id}/show`)
    this.hidden = this.hidden.filter((conversation) => conversation.id !== id)
    await this.reload()
  }

  // Work a message or a reconnection starts by itself: no screen waits for it, and the next message or reconnection does it
  // again. A failure is only reported to the console.
  #inBackground(work: Promise<unknown>) {
    work.catch((error: unknown) => console.warn('The chat could not be refreshed.', error))
  }

  #receive(message: ChatMessage) {
    // The account left from another page, or the creator removed it: the conversation is no longer its own.
    if ((message.kind === 'left' && message.mine) || (message.kind === 'removed' && message.aboutMe)) {
      this.#drop(message.conversationId)
      if (message.mine) {
        this.#inBackground(this.loadLeft())
      }

      return
    }

    const isOpen = this.openId === message.conversationId
    if (isOpen && !this.messages.some((entry) => entry.id === message.id)) {
      this.messages = [...this.messages, message]
    }

    const known = this.conversations.find((conversation) => conversation.id === message.conversationId)
    if (known === undefined) {
      // Told late: the conversation was hidden after this message.
      const last = this.hidden.find((conversation) => conversation.id === message.conversationId)?.lastMessage?.id
      if (last !== undefined && message.id <= last) {
        return
      }

      // A conversation someone else just started, or one this account hid: the list does not have it. A new message shows a
      // hidden conversation again (ADR 0036), so it leaves the hidden ones.
      this.hidden = this.hidden.filter((conversation) => conversation.id !== message.conversationId)
      // Read on the screen, it must not come back as unread.
      this.#inBackground(
        isOpen && !message.mine
          ? this.api.post(`${conversationsPath}/${message.conversationId}/read`).then(() => this.reload())
          : this.reload(),
      )
      return
    }

    const raise = !isOpen && !message.mine ? 1 : 0
    const updated = { ...known, lastMessage: message, unread: known.unread + raise }
    this.conversations = [updated, ...this.conversations.filter((conversation) => conversation.id !== known.id)]
    if (isOpen && !message.mine) {
      this.#inBackground(this.api.post(`${conversationsPath}/${message.conversationId}/read`))
    }

    // Someone came or went: the members shown come from the server.
    if (message.kind !== 'text') {
      this.#inBackground(this.reload())
    }
  }

  async #markRead(id: string) {
    const conversation = this.conversations.find((entry) => entry.id === id)
    if (conversation === undefined || conversation.unread === 0) {
      return
    }

    this.conversations = this.conversations.map((entry) => (entry.id === id ? { ...entry, unread: 0 } : entry))
    await this.api.post(`${conversationsPath}/${id}/read`)
  }

  // The first open follows start(), which already read the list. A later one follows a gap in which messages may have
  // been missed.
  async #reconnected() {
    if (!this.#connected) {
      this.#connected = true
      return
    }

    await this.reload()
    if (this.openId !== undefined) {
      await this.open(this.openId)
    }
  }
}
