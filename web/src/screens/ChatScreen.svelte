<script lang="ts">
  import { tick } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import { conversationName, type Chat } from '../lib/chat.svelte'
  import type { DirectoryResult } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import MessageCircle from '@lucide/svelte/icons/message-circle'
  import Plus from '@lucide/svelte/icons/plus'

  let { api, chat, conversation, error = '' }: { api: ApiClient; chat: Chat; conversation?: string; error?: string } = $props()

  const task = new Task()
  let creating = $state(false)
  let query = $state('')
  let title = $state('')
  let found = $state<DirectoryResult | null>(null)
  let chosenUsers = $state<string[]>([])
  let chosenGroups = $state<string[]>([])
  let draft = $state('')
  let thread = $state<HTMLOListElement | undefined>()

  const current = $derived(chat.conversations.find((entry) => entry.id === conversation))

  $effect(() => {
    const id = conversation
    if (id === undefined) {
      chat.close()
      return
    }

    void task.run(() => chat.open(id))
  })

  // Keeps the newest message in view when one arrives, unless the reader scrolled up to read older ones.
  $effect(() => {
    const count = chat.messages.length
    const list = thread
    if (count === 0 || list === undefined) {
      return
    }

    const nearBottom = list.scrollHeight - list.scrollTop - list.clientHeight < 120
    if (nearBottom || chat.messages[count - 1]?.mine === true) {
      void tick().then(() => list.scrollTo({ top: list.scrollHeight }))
    }
  })

  async function search() {
    await task.run(async () => {
      found = await api.get<DirectoryResult>(`/api/directory?query=${encodeURIComponent(query.trim())}`)
    })
  }

  async function start() {
    await task.run(async () => {
      const created = await chat.create({ title: title.trim() === '' ? undefined : title.trim(), userIds: chosenUsers, groupIds: chosenGroups })
      creating = false
      found = null
      query = ''
      title = ''
      chosenUsers = []
      chosenGroups = []
      location.hash = hrefOf({ name: 'chat', conversation: created.id })
    })
  }

  async function send() {
    const text = draft.trim()
    if (text === '') {
      return
    }

    if (await task.run(() => chat.send(text))) {
      draft = ''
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
</script>

<div class="chat" class:reading={conversation !== undefined}>
  <section class="list" aria-label={t('chat.conversations')}>
    <div class="toolbar">
      <h2>{t('chat.title')}</h2>
      <button type="button" class="secondary" onclick={() => (creating = !creating)} aria-expanded={creating}>
        <Plus size={16} strokeWidth={1.75} aria-hidden="true" />{t('chat.new')}
      </button>
    </div>

    <ErrorText message={error} />
    <ErrorText message={chat.streamError ? t('chat.stream-refused') : ''} />
    {#if creating}
      <div class="card new">
        <form class="inline" onsubmit={onSubmit(search)}>
          <label>
            {t('chat.find')}
            <input bind:value={query} required />
          </label>
          <button type="submit" class="secondary" disabled={task.busy}>{t('chat.search')}</button>
        </form>
        {#if found !== null}
          {#if found.users.length + found.groups.length === 0}
            <p class="muted">{t('chat.no-match')}</p>
          {:else}
            <form onsubmit={onSubmit(start)}>
              <fieldset>
                <legend>{t('chat.people')}</legend>
                {#each found.users as user (user.id)}
                  <label class="check"><input type="checkbox" value={user.id} bind:group={chosenUsers} />{user.displayName}</label>
                {/each}
                {#each found.groups as group (group.id)}
                  <label class="check"><input type="checkbox" value={group.id} bind:group={chosenGroups} />{t('chat.group-name', { name: group.name })}</label>
                {/each}
              </fieldset>
              <label>
                {t('chat.name')}
                <input bind:value={title} placeholder={t('chat.name-hint')} />
              </label>
              <button type="submit" disabled={task.busy || chosenUsers.length + chosenGroups.length === 0}>{t('chat.start')}</button>
            </form>
          {/if}
        {/if}
      </div>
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
              {#if entry.lastMessage !== null}<span class="preview">{entry.lastMessage.text}</span>{/if}
            </a>
          </li>
        {/each}
      </ul>
    {/if}
  </section>

  <section class="thread" aria-label={current === undefined ? t('chat.title') : conversationName(current)}>
    {#if conversation === undefined}
      <p class="empty muted"><MessageCircle size={18} strokeWidth={1.75} aria-hidden="true" />{t('chat.pick')}</p>
    {:else}
      <div class="toolbar">
        <a class="back" href={hrefOf({ name: 'chat' })}>{t('chat.back')}</a>
        <h3>{current === undefined ? '' : conversationName(current) || t('chat.nobody-left')}</h3>
        <button type="button" class="secondary" title={t('chat.hide-detail')} onclick={hide}>{t('chat.hide')}</button>
      </div>
      <ErrorText message={task.error} />
      <ol bind:this={thread} aria-label={t('chat.messages')}>
        {#if chat.hasMore}
          <li class="earlier"><button type="button" class="secondary" onclick={() => task.run(() => chat.loadEarlier())}>{t('chat.earlier')}</button></li>
        {/if}
        {#each chat.messages as message (message.id)}
          <li class:mine={message.mine}>
            <span class="meta">{message.mine ? t('chat.you') : (message.authorName ?? t('chat.deleted-account'))} · {formatDateTime(message.sentAt)}</span>
            <p>{message.text}</p>
          </li>
        {/each}
      </ol>
      <form class="composer" onsubmit={onSubmit(send)}>
        <textarea bind:value={draft} rows="2" aria-label={t('chat.message')} placeholder={t('chat.message-hint')} onkeydown={sendOnEnter}></textarea>
        <button type="submit" disabled={task.busy || draft.trim() === ''}>{t('chat.send')}</button>
      </form>
    {/if}
  </section>
</div>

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

  fieldset {
    display: grid;
    gap: 4px;
    margin: 0 0 12px;
    border: 1px solid var(--border);
    border-radius: var(--radius-control);
    padding: 8px 12px;
  }

  .check {
    display: flex;
    align-items: center;
    gap: 8px;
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
