<script lang="ts">
  import type { PendingQuestion } from '../lib/questions.svelte'
  import ConfirmDialog from './ConfirmDialog.svelte'

  let { pending }: { pending: PendingQuestion } = $props()
</script>

{#if pending.current}
  <ConfirmDialog
    title={pending.current.title}
    message={pending.current.message}
    confirmLabel={pending.current.confirmLabel}
    danger={pending.current.danger}
    onConfirm={() => pending.answer()}
    onCancel={() => pending.cancel()}
  />
{/if}
