<script lang="ts">
  import { filterPeople } from '../lib/chat.svelte'
  import type { ChatDirectory } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'
  import PresenceLabel from './PresenceLabel.svelte'
  import ServiceMark from './ServiceMark.svelte'

  let {
    directory,
    exclude = [],
    emptyText,
    users = $bindable([]),
    groups = $bindable([]),
    text = $bindable(''),
  }: { directory: ChatDirectory; exclude?: string[]; emptyText?: string; users?: string[]; groups?: string[]; text?: string } = $props()

  // The choice is kept apart from the boxes shown: someone ticked stays chosen while the filter hides them.
  function toggle(chosen: string[], id: string, checked: boolean): string[] {
    return checked ? [...chosen.filter((entry) => entry !== id), id] : chosen.filter((entry) => entry !== id)
  }

  const checkedOf = (event: Event) => (event.currentTarget as HTMLInputElement).checked

  const offered = $derived(directory.people.filter((person) => !exclude.includes(person.id)))
  const people = $derived(filterPeople(offered, text))
  const shownGroups = $derived(
    filterPeople(
      directory.groups.map((group) => ({ id: group.id, displayName: group.name, presence: null, isService: false })),
      text,
    ),
  )
</script>

{#if offered.length + directory.groups.length === 0}
  <p class="muted">{emptyText ?? (exclude.length === 0 ? t('chat.nobody-to-write') : t('chat.invite-none'))}</p>
{:else}
  <label>
    {t('chat.filter')}
    <input type="search" bind:value={text} autocomplete="off" />
  </label>
  {#if people.length + shownGroups.length === 0}
    <p class="muted">{t('chat.no-match')}</p>
  {/if}
  {#if people.length > 0}
    <fieldset>
      <legend>{t('chat.people')}</legend>
      <ul>
        {#each people as person (person.id)}
          <li>
            <label class="check"><input type="checkbox" checked={users.includes(person.id)} onchange={(event) => (users = toggle(users, person.id, checkedOf(event)))} />{person.displayName}{#if person.isService}<ServiceMark />{/if}</label>
            <PresenceLabel presence={person.presence} />
          </li>
        {/each}
      </ul>
    </fieldset>
  {/if}
  {#if shownGroups.length > 0}
    <fieldset>
      <legend>{t('chat.groups')}</legend>
      <ul>
        {#each shownGroups as group (group.id)}
          <li><label class="check"><input type="checkbox" checked={groups.includes(group.id)} onchange={(event) => (groups = toggle(groups, group.id, checkedOf(event)))} />{t('chat.group-name', { name: group.displayName })}</label></li>
        {/each}
      </ul>
    </fieldset>
  {/if}
{/if}

<style>
  fieldset {
    margin: 0;
    border: 1px solid var(--border);
    border-radius: var(--radius-control);
    padding: 8px 12px;
  }

  ul {
    display: grid;
    gap: 4px;
    max-height: 240px;
    margin: 0;
    overflow-y: auto;
    padding: 0;
    list-style: none;
  }

  li {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }

  .check {
    display: flex;
    align-items: center;
    gap: 8px;
  }
</style>
