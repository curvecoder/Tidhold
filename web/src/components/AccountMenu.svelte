<script lang="ts">
  import { initialsOf } from '../lib/avatar'
  import type { AccountProfile } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'
  import Icon from './Icon.svelte'
  import PopupMenu from './PopupMenu.svelte'

  let { user, calendarsOn, onSignOut }: { user: AccountProfile; calendarsOn: boolean; onSignOut: () => void } = $props()
</script>

<!-- The button is named after the account, so a screen reader says whose session is open, as the avatar shows. -->
<PopupMenu buttonClass="avatar-button" align="end">
  {#snippet trigger()}
    <span class="avatar" aria-hidden="true">{initialsOf(user.displayName)}</span>
    <span class="visually-hidden">{user.displayName}</span>
  {/snippet}
  {#snippet header()}
    <p class="name">{user.displayName}</p>
    <p class="user-name">{user.userName}</p>
  {/snippet}
  {#snippet items()}
    <a role="menuitem" tabindex="-1" href="#/account"><Icon name="account" size={18} />{t('app.account.mine')}</a>
    {#if calendarsOn}
      <a role="menuitem" tabindex="-1" href="#/calendars"><Icon name="calendar" size={18} />{t('app.nav.calendars')}</a>
    {/if}
    {#if user.isAdministrator}
      <a role="menuitem" tabindex="-1" href="#/admin"><Icon name="administration" size={18} />{t('app.nav.administration')}</a>
    {/if}
    <div role="separator"></div>
    <button type="button" role="menuitem" tabindex="-1" onclick={onSignOut}><Icon name="sign-out" size={18} />{t('app.sign-out')}</button>
  {/snippet}
</PopupMenu>

<style>
  :global(button.avatar-button) {
    min-width: 0;
    min-height: 0;
    padding: 2px;
    border-color: transparent;
    border-radius: 50%;
    background: transparent;
  }

  :global(button.avatar-button:hover),
  :global(button.avatar-button[aria-expanded='true']) {
    background: var(--sunken);
  }

  .avatar {
    display: grid;
    place-items: center;
    width: 32px;
    height: 32px;
    border-radius: 50%;
    background: var(--accent);
    color: var(--accent-text);
    font-size: 13px;
    font-weight: 600;
    letter-spacing: 0.02em;
  }

  .name {
    margin: 0;
    font-size: 14px;
    font-weight: 600;
  }

  .user-name {
    margin: 0;
    font-size: 13px;
    color: var(--muted);
  }
</style>
