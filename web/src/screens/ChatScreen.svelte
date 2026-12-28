<script lang="ts">
  import { onMount, tick, untrack } from 'svelte'
  import { conversationName, noticeOf, type Chat } from '../lib/chat.svelte'
  import type { ChatMessage, ChatPerson } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ConfirmDialog from '../components/ConfirmDialog.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import PeoplePicker from '../components/PeoplePicker.svelte'
  import PresenceLabel from '../components/PresenceLabel.svelte'
  import ServiceMark from '../components/ServiceMark.svelte'
  import MessageCircle from '@lucide/svelte/icons/message-circle'
  import Plus from '@lucide/svelte/icons/plus'
  import UserMinus from '@lucide/svelte/icons/user-minus'
  import UserPlus from '@lucide/svelte/icons/user-plus'

  let { chat, conversation, error = '' }: { chat: Chat; conversation?: string; error?: string } = $props()

  const task = new Task()
  const sending = new Task()
  let creating = $state(false)
  let inviting = $state(false)
  let title = $state('')
  let chosenUsers = $state<string[]>([])
  let chosenGroups = $state<string[]>([])
  let draft = $state('')
  /** The text not sent yet in the conversations that are not on screen. */
  const drafts = new Map<string, string>()
  let thread = $state<HTMLOListElement | undefined>()
  /** The question asked before leaving or removing someone, or null. */
  let confirming = $state<({ action: 'leave' } | { action: 'remove'; person: ChatPerson }) | null>(null)

  const current = $derived(chat.conversations.find((entry) => entry.id === conversation))

  onMount(() => {
    void task.run(() => Promise.all([chat.loadLeft(), chat.loadHidden()]).then(() => undefined))
  })

  $effect(() => {
    const id = conversation
    inviting = false
    // Asked about the conversation that was on screen: answered after a move to another one, it would act on that one.
    confirming = null
    if (id === undefined) {
      return
    }

    draft = drafts.get(id) ?? ''
    drafts.delete(id)
    // Only the address decides what is open: the state the opening reads must not start it again.
    untrack(() => void task.run(() => chat.open(id)))
    // Closed when the reader moves on, so that what arrives next counts as unread. The text typed there waits for its return.
    return () => {
      drafts.set(id, untrack(() => draft))
      chat.close()
    }
  })

  // Keeps the newest message in view when one arrives, unless the reader scrolled up to read older ones. Older messages
  // put before the others change nothing at the end, so the list stays where it is.
  let newest: number | undefined
  $effect(() => {
    const last = chat.messages.at(-1)
    const list = thread
    if (last === undefined || list === undefined) {
      newest = undefined
      return
    }

    if (last.id === newest) {
      return
    }

    const opening = newest === undefined
    newest = last.id

    const nearBottom = list.scrollHeight - list.scrollTop - list.clientHeight < 120
    if (opening || nearBottom || last.mine) {
      void tick().then(() => list.scrollTo({ top: list.scrollHeight }))
    }
  })

  function resetChoice() {
    title = ''
    chosenUsers = []
    chosenGroups = []
  }

  // The list is read each time it opens, so that the presence shown is the current one.
  async function toggleCreating() {
    creating = !creating
    inviting = false
    resetChoice()
    if (creating) {
      await task.run(() => chat.loadDirectory())
    }
  }

  async function toggleInviting() {
    inviting = !inviting
    creating = false
    resetChoice()
    if (inviting) {
      await task.run(() => chat.loadDirectory())
    }
  }

  async function start() {
    await task.run(async () => {
      const created = await chat.create({ title: title.trim() === '' ? undefined : title.trim(), userIds: chosenUsers, groupIds: chosenGroups })
      creating = false
      resetChoice()
      location.hash = hrefOf({ name: 'chat', conversation: created.id })
    })
  }

  async function invite() {
    const id = conversation
    if (id === undefined) {
      return
    }

    if (await task.run(() => chat.invite(id, { userIds: chosenUsers, groupIds: chosenGroups }))) {
      inviting = false
      resetChoice()
    }
  }

  async function send() {
    const text = draft.trim()
    // A second Enter before the answer would send the message again.
    if (text === '' || sending.busy) {
      return
    }

    const id = conversation
    const typed = draft
    draft = ''
    if ((await sending.run(() => chat.send(text))) || id === undefined) {
      return
    }

    // Not sent: the text goes back before what was typed since, in its own conversation.
    const giveBack = (since: string) => (since === '' ? typed : `${typed}\n${since}`)
    if (conversation === id) {
      draft = giveBack(draft)
    } else {
      drafts.set(id, giveBack(drafts.get(id) ?? ''))
    }
  }

  function sendOnEnter(event: KeyboardEvent) {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
      event.preventDefault()
      void send()
    }
  }

  // Nothing is lost by hiding, and the next message shows the conversation again: no confirmation is asked.
  async function hide() {
    const id = conversation
    if (id !== undefined && (await task.run(() => chat.hide(id)))) {
      location.hash = hrefOf({ name: 'chat' })
    }
  }

  async function confirmed() {
    const id = conversation
    const question = confirming
    if (id === undefined || question === null) {
      return
    }

    const done = await task.run(() => (question.action === 'leave' ? chat.leave(id) : chat.remove(id, question.person.id)))
    confirming = null
    if (done && question.action === 'leave' && conversation === id) {
      location.hash = hrefOf({ name: 'chat' })
    }
  }

  async function show(id: string) {
    if (await task.run(() => chat.show(id))) {
      location.hash = hrefOf({ name: 'chat', conversation: id })
    }
  }

  async function rejoin(id: string) {
    if (await task.run(() => chat.rejoin(id))) {
      location.hash = hrefOf({ name: 'chat', conversation: id })
    }
  }

  /** A notice in the reader's language, a deleted account standing in for a name that no longer exists. */
  function noticeText(message: ChatMessage): string {
    const notice = noticeOf(message)
    if (notice === undefined) {
      return message.text
    }

    const values = Object.fromEntries(Object.entries(notice.values).map(([name, value]) => [name, value ?? t('chat.deleted-account')]))
    return t(notice.key, values)
  }

  const currentName = $derived(current === undefined ? '' : conversationName(current) || t('chat.nobody-left'))
</script>

<div class="chat" class:reading={conversation !== undefined}>
  <section class="list" aria-label={t('chat.conversations')}>
    <div class="toolbar">
      <h2>{t('chat.title')}</h2>
      <button type="button" class="secondary" onclick={toggleCreating} aria-expanded={creating}>
        <Plus size={16} strokeWidth={1.75} aria-hidden="true" />{t('chat.new')}
      </button>
    </div>

    <ErrorText message={error} />
    <ErrorText message={conversation === undefined ? task.error : ''} />
    <ErrorText message={chat.streamError ? t('chat.stream-refused') : ''} />
    {#if creating}
      <form class="card new" aria-label={t('chat.new')} onsubmit={onSubmit(start)}>
        {#if chat.directory !== null}
          <PeoplePicker directory={chat.directory} bind:users={chosenUsers} bind:groups={chosenGroups} />
          <label>
            {t('chat.name')}
            <input bind:value={title} placeholder={t('chat.name-hint')} />
          </label>
          <button type="submit" disabled={task.busy || chosenUsers.length + chosenGroups.length === 0}>{t('chat.start')}</button>
        {/if}
      </form>
    {/if}

    {#if chat.conversations.length === 0}
      <p class="muted">{t('chat.none')}</p>
    {:else}
      <ul>
        {#each chat.conversations as entry (entry.id)}
          <li>
            <a href={hrefOf({ name: 'chat', conversation: entry.id })} aria-current={entry.id === conversation ? 'page' : undefined}>
              <span class="who">{conversationName(entry) || t('chat.nobody-left')}</span>
              {#if entry.unread > 0}<span class="badge" aria-label={tn('chat.unread', entry.unread)}>{entry.unread}</span>{/if}
              {#if entry.lastMessage !== null}<span class="preview">{noticeText(entry.lastMessage)}</span>{/if}
            </a>
          </li>
        {/each}
      </ul>
    {/if}

    {#if chat.hidden.length > 0}
      <h3 class="left-title">{t('chat.hidden-title')}</h3>
      <ul aria-label={t('chat.hidden-title')}>
        {#each chat.hidden as entry (entry.id)}
          {@const name = conversationName(entry) || t('chat.nobody-left')}
          <li class="left">
            <span class="who">{name}</span>
            <button type="button" class="secondary" aria-label={t('chat.show-label', { name })} onclick={() => show(entry.id)} disabled={task.busy}>
              {t('chat.show')}
            </button>
          </li>
        {/each}
      </ul>
    {/if}

    {#if chat.left.length > 0}
      <h3 class="left-title">{t('chat.left-title')}</h3>
      <ul aria-label={t('chat.left-title')}>
        {#each chat.left as entry (entry.id)}
          {@const name = entry.title ?? entry.members.map((member) => member.displayName).join(', ')}
          <li class="left">
            <span class="who">{name || t('chat.nobody-left')}</span>
            <button type="button" class="secondary" aria-label={t('chat.rejoin-label', { name: name || t('chat.nobody-left') })} onclick={() => rejoin(entry.id)} disabled={task.busy}>
              {t('chat.rejoin')}
            </button>
          </li>
        {/each}
      </ul>
    {/if}
  </section>

  <section class="thread" aria-label={current === undefined ? t('chat.title') : currentName}>
    {#if conversation === undefined}
      <p class="empty muted"><MessageCircle size={18} strokeWidth={1.75} aria-hidden="true" />{t('chat.pick')}</p>
    {:else}
      <div class="toolbar">
        <a class="back" href={hrefOf({ name: 'chat' })}>{t('chat.back')}</a>
        <h3>{currentName}</h3>
        {#if current?.isGroup}
          <button type="button" class="secondary" onclick={toggleInviting} aria-expanded={inviting}>
            <UserPlus size={16} strokeWidth={1.75} aria-hidden="true" />{t('chat.invite')}
          </button>
        {/if}
        <button type="button" class="secondary" title={t('chat.hide-detail')} onclick={hide}>{t('chat.hide')}</button>
        {#if current?.isGroup}
          <button type="button" class="danger" onclick={() => (confirming = { action: 'leave' })}>{t('chat.leave')}</button>
        {/if}
      </div>
      {#if current !== undefined && current.members.length > 0}
        <ul class="members" aria-label={t('chat.members')}>
          {#each current.members as member (member.id)}
            <li>
              <span>{member.displayName}{#if member.isService}<ServiceMark />{/if}</span>
              <PresenceLabel presence={member.presence} />
              {#if current.isCreator}
                <button
                  type="button"
                  class="icon danger"
                  aria-label={t('chat.remove-label', { name: member.displayName })}
                  title={t('chat.remove-label', { name: member.displayName })}
                  onclick={() => (confirming = { action: 'remove', person: member })}
                >
                  <UserMinus size={16} strokeWidth={1.75} aria-hidden="true" />
                </button>
              {/if}
            </li>
          {/each}
        </ul>
      {/if}
      {#if inviting && chat.directory !== null && current !== undefined}
        <form class="card new" aria-label={t('chat.invite')} onsubmit={onSubmit(invite)}>
          <PeoplePicker directory={chat.directory} exclude={current.members.map((member) => member.id)} bind:users={chosenUsers} bind:groups={chosenGroups} />
          <button type="submit" disabled={task.busy || chosenUsers.length + chosenGroups.length === 0}>{t('chat.invite-send')}</button>
        </form>
      {/if}
      <ErrorText message={task.error} />
      <ErrorText message={sending.error} />
      <ol bind:this={thread} aria-label={t('chat.messages')}>
        {#if chat.hasMore}
          <li class="earlier"><button type="button" class="secondary" disabled={task.busy} onclick={() => task.run(() => chat.loadEarlier())}>{t('chat.earlier')}</button></li>
        {/if}
        {#each chat.messages as message (message.id)}
          {#if message.kind === 'text'}
            <li class:mine={message.mine}>
              <span class="meta">{message.mine ? t('chat.you') : (message.authorName ?? t('chat.deleted-account'))} · {formatDateTime(message.sentAt)}</span>
              <p>{message.text}</p>
            </li>
          {:else}
            <li class="notice">{noticeText(message)} · <span class="meta">{formatDateTime(message.sentAt)}</span></li>
          {/if}
        {/each}
      </ol>
      <form class="composer" onsubmit={onSubmit(send)}>
        <textarea bind:value={draft} rows="2" aria-label={t('chat.message')} placeholder={t('chat.message-hint')} onkeydown={sendOnEnter}></textarea>
        <button type="submit" disabled={sending.busy || draft.trim() === ''}>{t('chat.send')}</button>
      </form>
    {/if}
  </section>
</div>

{#if confirming !== null && current !== undefined}
  {#if confirming.action === 'leave'}
    <ConfirmDialog
      title={t('chat.leave-title')}
      message={t('chat.leave-message')}
      confirmLabel={t('chat.leave')}
      danger
      busy={task.busy}
      onConfirm={confirmed}
      onCancel={() => (confirming = null)}
    />
  {:else}
    <ConfirmDialog
      title={t('chat.remove-title', { name: confirming.person.displayName })}
      message={t('chat.remove-message', { name: confirming.person.displayName })}
      confirmLabel={t('chat.remove')}
      danger
      busy={task.busy}
      onConfirm={confirmed}
      onCancel={() => (confirming = null)}
    />
  {/if}
{/if}

<style>
  .chat {
    display: grid;
    grid-template-columns: minmax(220px, 300px) 1fr;
    gap: 24px;
    align-items: start;
  }

  .toolbar {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }

  .toolbar h3 {
    flex: 1;
    margin: 0;
  }

  .new {
    display: grid;
    gap: 12px;
    margin-bottom: 12px;
  }

  .members {
    display: flex;
    flex-wrap: wrap;
    gap: 4px 16px;
    margin: 0;
    padding: 0;
    color: var(--text);
    font-size: 13px;
    list-style: none;
  }

  .members li {
    display: inline-flex;
    align-items: center;
    gap: 6px;
  }

  .members button {
    min-width: 28px;
    min-height: 28px;
  }

  .left-title {
    margin: 20px 0 8px;
    color: var(--muted);
    font-size: 13px;
    font-weight: 500;
  }

  ul li.left {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    padding: 4px 12px;
  }

  ul {
    display: grid;
    gap: 2px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  ul a {
    display: grid;
    grid-template-columns: 1fr auto;
    gap: 2px 8px;
    border-radius: var(--radius-control);
    padding: 8px 12px;
    color: var(--text);
    text-decoration: none;
    transition: background-color 120ms var(--ease);
  }

  ul a:hover {
    background: var(--sunken);
  }

  ul a[aria-current='page'] {
    background: var(--accent-soft);
  }

  .who {
    overflow: hidden;
    font-weight: 500;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .badge {
    border-radius: 10px;
    padding: 0 8px;
    background: var(--accent);
    color: var(--accent-text);
    font-size: 12px;
    font-variant-numeric: tabular-nums;
    line-height: 20px;
  }

  .preview {
    grid-column: 1 / -1;
    overflow: hidden;
    color: var(--muted);
    font-size: 13px;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .thread {
    display: grid;
    gap: 12px;
    min-width: 0;
  }

  .empty {
    display: flex;
    align-items: center;
    gap: 8px;
  }

  ol {
    display: grid;
    gap: 8px;
    max-height: min(60vh, 640px);
    margin: 0;
    overflow-y: auto;
    border: 1px solid var(--border);
    border-radius: var(--radius-card);
    padding: 12px;
    background: var(--surface);
    list-style: none;
  }

  ol li {
    justify-self: start;
    max-width: min(80%, 640px);
    border-radius: var(--radius-control);
    padding: 8px 12px;
    background: var(--sunken);
  }

  ol li.mine {
    justify-self: end;
    background: var(--accent-soft);
  }

  ol li.earlier {
    justify-self: center;
    background: none;
  }

  ol li.notice {
    justify-self: center;
    max-width: 100%;
    padding: 2px 12px;
    background: none;
    color: var(--muted);
    font-size: 13px;
    font-style: italic;
    text-align: center;
  }

  .meta {
    color: var(--muted);
    font-size: 12px;
  }

  ol p {
    margin: 2px 0 0;
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }

  .composer {
    display: grid;
    grid-template-columns: 1fr auto;
    gap: 8px;
    align-items: end;
  }

  textarea {
    resize: vertical;
  }

  .back {
    display: none;
  }

  @media (max-width: 720px) {
    .chat {
      grid-template-columns: 1fr;
    }

    .chat.reading .list,
    .chat:not(.reading) .thread {
      display: none;
    }

    .back {
      display: inline;
    }
  }
</style>
