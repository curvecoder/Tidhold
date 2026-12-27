<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import { t } from '../lib/i18n.svelte'
  import {
    currentEnvironment,
    currentSubscription,
    pushAvailability,
    pushPath,
    subscribeThisDevice,
    unsubscribeThisDevice,
    type PushAvailability,
    type PushKinds,
    type PushState,
  } from '../lib/push'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let push = $state<PushState | null>(null)
  let availability = $state<PushAvailability>('unsupported')
  let thisEndpoint = $state<string | null>(null)
  let refused = $state(false)
  let tested = $state(false)
  const loading = new Task()
  const changing = new Task()

  const thisDevice = $derived(push?.devices.find((device) => device.endpoint === thisEndpoint))

  async function load() {
    push = await api.get<PushState>(pushPath)
    availability = pushAvailability(currentEnvironment())
    thisEndpoint = availability === 'ready' ? ((await currentSubscription())?.endpoint ?? null) : null
  }

  async function turnOn() {
    const key = push?.publicKey
    if (!key) {
      return
    }

    refused = false
    await changing.run(async () => {
      refused = !(await subscribeThisDevice(api, key))
      await load()
    })
  }

  async function turnOff() {
    await changing.run(async () => {
      await unsubscribeThisDevice(api, thisDevice)
      await load()
    })
  }

  async function remove(id: number) {
    await changing.run(async () => {
      await api.delete(`${pushPath}/devices/${id}`)
      await load()
    })
  }

  async function choose(kind: keyof PushKinds, event: Event) {
    if (push === null) {
      return
    }

    const box = event.currentTarget as HTMLInputElement
    const kinds = { ...push.kinds, [kind]: box.checked }
    if (await changing.run(() => api.put(`${pushPath}/kinds`, kinds))) {
      push.kinds = kinds
    } else {
      box.checked = !box.checked
    }
  }

  async function test() {
    tested = false
    tested = await changing.run(() => api.post(`${pushPath}/test`))
  }

  onMount(() => {
    void loading.run(load)
  })
</script>

{#if push?.available}
  <section class="card">
    <h3>{t('push.title')}</h3>
    <p class="muted">{t('push.intro')}</p>
    {#if availability === 'needs-install'}
      <p>{t('push.needs-install')}</p>
    {:else if availability === 'unsupported'}
      <p class="muted">{t('push.unsupported')}</p>
    {:else if availability === 'denied'}
      <p>{t('push.denied')}</p>
    {:else if thisDevice}
      <p>{t('push.on-here')}</p>
      <div class="actions">
        <button type="button" onclick={test} disabled={changing.busy}>{t('push.test')}</button>
        <button type="button" onclick={turnOff} disabled={changing.busy}>{t('push.turn-off')}</button>
      </div>
      {#if tested}
        <p class="muted" role="status">{t('push.test-sent')}</p>
      {/if}
    {:else}
      <button type="button" class="primary" onclick={turnOn} disabled={changing.busy}>{t('push.turn-on')}</button>
      {#if refused}
        <p role="status">{t('push.refused')}</p>
      {/if}
    {/if}

    <fieldset>
      <legend>{t('push.kinds')}</legend>
      <label class="check"><input type="checkbox" checked={push.kinds.messages} onchange={(event) => choose('messages', event)} disabled={changing.busy} />{t('push.kind.messages')}</label>
      <label class="check"><input type="checkbox" checked={push.kinds.shares} onchange={(event) => choose('shares', event)} disabled={changing.busy} />{t('push.kind.shares')}</label>
      <label class="check"><input type="checkbox" checked={push.kinds.drops} onchange={(event) => choose('drops', event)} disabled={changing.busy} />{t('push.kind.drops')}</label>
    </fieldset>

    {#if push.devices.length > 0}
      <h4>{t('push.devices')}</h4>
      <ul class="devices">
        {#each push.devices as device (device.id)}
          <li>
            <span>{device.name}{#if device.endpoint === thisEndpoint}<span class="muted"> · {t('push.this-device')}</span>{/if}</span>
            <button type="button" onclick={() => remove(device.id)} disabled={changing.busy} aria-label={t('push.remove', { name: device.name })}>{t('push.remove-short')}</button>
          </li>
        {/each}
      </ul>
    {/if}
    <ErrorText message={changing.error} />
  </section>
{/if}
<ErrorText message={loading.error} />

<style>
  .actions {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }

  fieldset {
    border: none;
    margin: 16px 0 0;
    padding: 0;
    display: grid;
    gap: 8px;
  }

  legend {
    padding: 0;
    margin-bottom: 8px;
  }

  .check {
    display: flex;
    align-items: center;
    gap: 8px;
  }

  .devices {
    list-style: none;
    margin: 0;
    padding: 0;
    display: grid;
    gap: 4px;
  }

  .devices li {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    min-height: 36px;
  }
</style>
