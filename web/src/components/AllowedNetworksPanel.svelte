<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { AllowedNetworksView } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { containsAddress, withNetwork, withoutNetwork } from '../lib/networks'
  import { needsReauthentication } from '../lib/settings'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  type ListName = 'administration' | 'signed-in-area'

  let view = $state<AllowedNetworksView | null>(null)
  let drafts = $state<Record<ListName, string>>({ administration: '', 'signed-in-area': '' })
  // The change waiting for the password and second factor, sent again once they are typed (ADR 0037).
  let waitingForPassword = $state<(() => Promise<void>) | null>(null)
  const task = new Task()

  const lists = $derived(
    view === null
      ? []
      : [
          {
            name: 'administration' as const,
            title: 'allowed-networks.administration-title',
            intro: 'allowed-networks.administration-intro',
            networks: view.administration,
            readOnly: view.administrationFromSettingsFile,
          },
          {
            name: 'signed-in-area' as const,
            title: 'allowed-networks.signed-in-title',
            intro: 'allowed-networks.signed-in-intro',
            networks: view.signedInArea,
            readOnly: false,
          },
        ],
  )

  async function load() {
    view = await api.get<AllowedNetworksView>('/api/admin/allowed-networks')
  }

  /** Sends the whole list, and keeps the change for the dialog when the server first wants the password and second factor again. */
  async function replace(list: ListName, networks: string[]) {
    const work = async () => {
      await api.put(apiPath('admin', 'allowed-networks', list), { networks })
      drafts[list] = ''
      await load()
    }

    await task.run(async () => {
      try {
        await work()
      } catch (error) {
        if (!needsReauthentication(error)) {
          throw error
        }

        waitingForPassword = work
      }
    })
  }

  async function reauthenticated() {
    const work = waitingForPassword
    waitingForPassword = null
    if (work !== null) {
      await task.run(work)
    }
  }

  onMount(() => {
    void task.run(load)
  })
</script>

<section class="card">
  <h3>{t('admin.tab.allowed')}</h3>
  <p class="muted">{t('allowed-networks.intro')}</p>
  {#if view}
    <p>{t('allowed-networks.your-address', { address: view.yourAddress })}</p>
  {/if}
  <p class="muted">{t('allowed-networks.recovery')}</p>
  <ErrorText message={task.error} />
</section>

{#each lists as list (list.name)}
  <section class="card" data-list={list.name}>
    <h3>{t(list.title)}</h3>
    <p class="muted">{t(list.intro)}</p>
    {#if list.readOnly}
      <p role="note">{t('allowed-networks.from-settings-file')}</p>
    {/if}
    {#if list.networks.length === 0}
      <p class="muted">{t('allowed-networks.everyone')}</p>
    {:else}
      <table aria-label={t(list.title)}>
        <tbody>
          {#each list.networks as network (network)}
            <tr>
              <td><code>{network}</code></td>
              {#if !list.readOnly}
                <td>
                  <button type="button" class="secondary" disabled={task.busy} onclick={() => replace(list.name, withoutNetwork(list.networks, network))}>
                    {t('allowed-networks.remove')}
                  </button>
                </td>
              {/if}
            </tr>
          {/each}
        </tbody>
      </table>
    {/if}
    {#if !list.readOnly && view}
      <form class="inline" onsubmit={onSubmit(() => replace(list.name, withNetwork(list.networks, drafts[list.name])))}>
        <label>
          {t('allowed-networks.network')}
          <input bind:value={drafts[list.name]} required placeholder="192.168.1.0/24" autocomplete="off" />
        </label>
        <button disabled={task.busy}>{t('allowed-networks.add')}</button>
        <button
          type="button"
          class="secondary"
          disabled={task.busy || containsAddress(list.networks, view.yourAddress)}
          onclick={() => view && replace(list.name, withNetwork(list.networks, view.yourAddress))}
        >
          {t('allowed-networks.add-mine')}
        </button>
      </form>
    {/if}
  </section>
{/each}

{#if waitingForPassword}
  <ReauthenticationDialog {api} onConfirmed={reauthenticated} onCancel={() => (waitingForPassword = null)} />
{/if}
