<script lang="ts">
  import { tick, type Snippet } from 'svelte'
  import { menuIndexAfter } from '../lib/menus'

  // A menu button (WAI-ARIA pattern): the button opens a list of items that the arrows, Home and End move through.
  // Escape closes it and gives the focus back to the button. A click outside or the focus leaving closes it too.
  let {
    label,
    buttonClass = 'secondary',
    align = 'start',
    trigger,
    header,
    items,
  }: {
    /** Name of the button when its content shows no text, such as an avatar. */
    label?: string
    buttonClass?: string
    align?: 'start' | 'end'
    trigger: Snippet
    /** Text shown above the items, outside the menu itself, such as the name of the account. */
    header?: Snippet
    /** The items: elements with role="menuitem" and tabindex="-1", or role="separator". */
    items: Snippet
  } = $props()

  const id = $props.id()
  let open = $state(false)
  let root = $state<HTMLElement>()
  let button = $state<HTMLButtonElement>()
  let menu = $state<HTMLElement>()

  function itemsOf(): HTMLElement[] {
    return menu === undefined ? [] : [...menu.querySelectorAll<HTMLElement>('[role="menuitem"]')]
  }

  function focusItem(index: number) {
    itemsOf()[index]?.focus()
  }

  // The menu renders on the next tick, so the item takes the focus once it exists.
  async function show(index: 'first' | 'last') {
    open = true
    await tick()
    focusItem(index === 'first' ? 0 : itemsOf().length - 1)
  }

  function hide(returnFocus: boolean) {
    open = false
    if (returnFocus) {
      button?.focus()
    }
  }

  function toggle() {
    if (open) {
      hide(false)
    } else {
      void show('first')
    }
  }

  function buttonKeydown(event: KeyboardEvent) {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault()
      void show(event.key === 'ArrowDown' ? 'first' : 'last')
    }
  }

  function menuKeydown(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      event.preventDefault()
      event.stopPropagation()
      hide(true)
      return
    }

    if (event.key === 'Tab') {
      hide(false)
      return
    }

    const list = itemsOf()
    const next = menuIndexAfter(event.key, list.indexOf(document.activeElement as HTMLElement), list.length)
    if (next !== undefined) {
      event.preventDefault()
      focusItem(next)
    }
  }

  // Runs after the item's own handler: an item that moved the focus elsewhere keeps it there.
  function menuClick(event: MouseEvent) {
    if ((event.target as Element).closest('[role="menuitem"]') === null) {
      return
    }

    hide(menu?.contains(document.activeElement) ?? false)
  }

  function focusOut(event: FocusEvent) {
    if (open && !(root?.contains(event.relatedTarget as Node | null) ?? false)) {
      hide(false)
    }
  }

  $effect(() => {
    if (!open) {
      return
    }

    const outside = (event: PointerEvent) => {
      if (!(root?.contains(event.target as Node) ?? false)) {
        hide(false)
      }
    }
    window.addEventListener('pointerdown', outside)
    return () => window.removeEventListener('pointerdown', outside)
  })
</script>

<div class="menu-root" bind:this={root} onfocusout={focusOut}>
  <button
    type="button"
    class={buttonClass}
    bind:this={button}
    id="{id}-button"
    aria-label={label}
    aria-haspopup="menu"
    aria-expanded={open}
    aria-controls={open ? `${id}-menu` : undefined}
    onclick={toggle}
    onkeydown={buttonKeydown}
  >
    {@render trigger()}
  </button>
  {#if open}
    <div class="popup" data-align={align}>
      {#if header}
        <div class="header">{@render header()}</div>
      {/if}
      <div role="menu" id="{id}-menu" aria-labelledby="{id}-button" tabindex="-1" bind:this={menu} onkeydown={menuKeydown} onclick={menuClick}>
        {@render items()}
      </div>
    </div>
  {/if}
</div>

<style>
  .menu-root {
    position: relative;
    display: inline-block;
  }

  .popup {
    position: absolute;
    top: calc(100% + 4px);
    z-index: 35;
    min-width: 224px;
    max-width: calc(100vw - 24px);
    box-sizing: border-box;
    padding: 4px;
    background: var(--surface);
    border: 1px solid var(--border-strong);
    border-radius: var(--radius-card);
    box-shadow: 0 8px 24px rgb(0 0 0 / 12%);
  }

  .popup[data-align='start'] {
    left: 0;
  }

  .popup[data-align='end'] {
    right: 0;
  }

  .header {
    padding: 8px 12px;
    border-bottom: 1px solid var(--border);
    margin-bottom: 4px;
  }

  [role='menu'] {
    display: grid;
    gap: 0;
  }

  [role='menu']:focus {
    outline: none;
  }

  [role='menu'] :global([role='menuitem']) {
    display: flex;
    align-items: center;
    justify-content: flex-start;
    gap: 12px;
    width: 100%;
    min-height: 36px;
    box-sizing: border-box;
    padding: 0 12px;
    border: none;
    border-radius: var(--radius-control);
    background: transparent;
    color: var(--text);
    font: inherit;
    font-size: 14px;
    font-weight: 400;
    text-align: left;
    text-decoration: none;
    white-space: nowrap;
    cursor: pointer;
  }

  [role='menu'] :global([role='menuitem']:hover),
  [role='menu'] :global([role='menuitem']:focus) {
    background: var(--sunken);
    outline: none;
  }

  [role='menu'] :global([role='menuitem']:focus-visible) {
    outline: 2px solid var(--accent);
    outline-offset: -2px;
  }

  [role='menu'] :global([role='separator']) {
    height: 1px;
    margin: 4px 0;
    background: var(--border);
  }

  @media (max-width: 40rem) {
    [role='menu'] :global([role='menuitem']) {
      min-height: 44px;
    }
  }
</style>
