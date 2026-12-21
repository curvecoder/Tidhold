<script lang="ts">
  import { onMount } from 'svelte'
  import { t } from '../lib/i18n.svelte'

  let {
    title,
    message,
    confirmLabel,
    danger = false,
    busy = false,
    onConfirm,
    onCancel,
  }: { title: string; message: string; confirmLabel: string; danger?: boolean; busy?: boolean; onConfirm: () => void; onCancel: () => void } = $props()

  const id = $props.id()
  let dialog: HTMLDialogElement | undefined = $state()
  let cancel: HTMLButtonElement | undefined = $state()

  onMount(() => {
    // The element that opened the question gets the focus back, as a native confirm() would give it.
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    // A modal dialog keeps the page behind it out of reach of the keyboard and of screen readers. The safe answer has
    // the focus first, so a hurried Enter never deletes anything.
    dialog?.showModal()
    cancel?.focus()
    return () => opener?.focus()
  })
</script>

<!-- Escape closes the native dialog itself, and its close event is the cancellation. -->
<dialog bind:this={dialog} class="confirm" role="alertdialog" aria-labelledby="{id}-title" aria-describedby="{id}-message" onclose={onCancel}>
  <h2 id="{id}-title">{title}</h2>
  <p id="{id}-message">{message}</p>
  <div class="actions">
    <button type="button" class="secondary" bind:this={cancel} onclick={onCancel}>{t('confirm.cancel')}</button>
    <button type="button" class={danger ? 'danger-solid' : ''} disabled={busy} onclick={onConfirm}>{confirmLabel}</button>
  </div>
</dialog>

<style>
  .confirm {
    box-sizing: border-box;
    width: min(448px, calc(100vw - 32px));
    padding: 24px;
    border: 1px solid var(--border);
    border-radius: var(--radius-card);
    background: var(--surface);
    color: var(--text);
  }

  .confirm::backdrop {
    background: rgb(12 12 13 / 48%);
  }

  h2 {
    margin-bottom: 8px;
    font-size: 16px;
  }

  p {
    margin-bottom: 20px;
    color: var(--secondary);
  }

  .actions {
    justify-content: flex-end;
  }

  .danger-solid {
    border-color: var(--danger);
    background: var(--danger);
    color: var(--surface);
  }

  .danger-solid:hover:not(:disabled) {
    background: color-mix(in srgb, var(--danger) 88%, var(--text));
  }
</style>
