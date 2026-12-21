import type { ChatMessage, ConversationSummary, MessagePage } from './contracts'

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
  readonly unread = $derived(this.conversations.reduce((total, conversation) => total + conversation.unread, 0))

  #stream: EventStream | undefined
  #connected = false
  #refusals = 0

  constructor(
    private readonly api: ChatApi,
    private readonly openStream: (url: string) => EventStream,
    private readonly delay: (milliseconds: number) => Promise<void> = wait,
  ) {}

  async start(): Promise<void> {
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
  }

  #open() {
    this.#stream?.close()
    this.#connected = false
    const stream = this.openStream(chatEventsUrl)
    this.#stream = stream
    stream.addEventListener('message', (event) => this.#receive(JSON.parse(event.data) as ChatMessage))
    stream.addEventListener('open', () => {
      this.#refusals = 0
      this.streamError = false
      void this.#reconnected()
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
    this.openId = id
    const page = await this.api.get<MessagePage>(messagesPath(id))
    if (this.openId !== id) {
      return
    }

    this.messages = page.messages
    this.hasMore = page.hasMore
    await this.#markRead(id)
  }

  close() {
    this.openId = undefined
    this.messages = []
    this.hasMore = false
  }

  async loadEarlier(): Promise<void> {
    const id = this.openId
    const oldest = this.messages[0]
    if (id === undefined || oldest === undefined) {
      return
    }

    const page = await this.api.get<MessagePage>(`${messagesPath(id)}?before=${oldest.id}`)
    if (this.openId === id) {
      this.messages = [...page.messages, ...this.messages]
      this.hasMore = page.hasMore
    }
  }

  async send(text: string): Promise<void> {
    const id = this.openId
    if (id === undefined) {
      return
    }

    this.#receive(await this.api.post<ChatMessage>(messagesPath(id), { text }))
  }

  /** Starts a conversation, or finds the one already held with the same single person. */
  async create(request: { title?: string; userIds: string[]; groupIds: string[] }): Promise<ConversationSummary> {
    const created = await this.api.post<ConversationSummary>(conversationsPath, request)
    await this.reload()
    return created
  }

  /** Takes the conversation off the list until its next message. The account stays in it (ADR 0036). */
  async hide(id: string): Promise<void> {
    await this.api.post(`${conversationsPath}/${id}/hide`)
    if (this.openId === id) {
      this.close()
    }

    this.conversations = this.conversations.filter((conversation) => conversation.id !== id)
  }

  #receive(message: ChatMessage) {
    const known = this.conversations.find((conversation) => conversation.id === message.conversationId)
    if (known === undefined) {
      // A conversation someone else just started, or one this account hid: the list does not have it.
      void this.reload()
      return
    }

    const isOpen = this.openId === message.conversationId
    if (isOpen && !this.messages.some((entry) => entry.id === message.id)) {
      this.messages = [...this.messages, message]
    }

    const raise = !isOpen && !message.mine ? 1 : 0
    const updated = { ...known, lastMessage: message, unread: known.unread + raise }
    this.conversations = [updated, ...this.conversations.filter((conversation) => conversation.id !== known.id)]
    if (isOpen && !message.mine) {
      void this.api.post(`${conversationsPath}/${message.conversationId}/read`)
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
