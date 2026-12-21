import type { HomeMoveSummary } from './contracts'
import { formatSize } from './files'
import { t } from './i18n.svelte'

const labels: Record<HomeMoveSummary['state'], string> = {
  queued: 'moves.state.queued',
  copying: 'moves.state.copying',
  switched: 'moves.state.switched',
  done: 'moves.state.done',
  failed: 'moves.state.failed',
  cancelled: 'moves.state.cancelled',
}

/** What a move is doing, with the share copied while it copies. */
export function moveStatus(move: HomeMoveSummary, locale?: string): string {
  if (move.state !== 'copying') {
    return t(labels[move.state])
  }

  // Files changed during the copy are copied again, so the bytes written can exceed the size of the home.
  const percent = move.bytesTotal === 0 ? 0 : Math.min(100, Math.floor((move.bytesCopied * 100) / move.bytesTotal))
  return t('moves.copying', { state: t(labels.copying), percent, size: formatSize(move.bytesTotal, locale) })
}

/** Whether the home is still read-only because of this move. */
export function isRunning(move: HomeMoveSummary): boolean {
  return move.state === 'queued' || move.state === 'copying' || move.state === 'switched'
}

/** Whether the move can still be cancelled: once the home switched, going back is a move in the other direction. */
export function canCancel(move: HomeMoveSummary): boolean {
  return move.state === 'queued' || move.state === 'copying'
}
