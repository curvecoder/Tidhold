import type { HomeMoveSummary } from './contracts'
import { formatSize } from './files'

const labels: Record<HomeMoveSummary['state'], string> = {
  queued: 'Waiting',
  copying: 'Copying',
  switched: 'Finishing',
  done: 'Done',
  failed: 'Failed',
  cancelled: 'Cancelled',
}

/** What a move is doing, with the share copied while it copies. */
export function moveStatus(move: HomeMoveSummary, locale?: string): string {
  if (move.state !== 'copying') {
    return labels[move.state]
  }

  // Files changed during the copy are copied again, so the bytes written can exceed the size of the home.
  const percent = move.bytesTotal === 0 ? 0 : Math.min(100, Math.floor((move.bytesCopied * 100) / move.bytesTotal))
  return `${labels.copying}: ${percent}% of ${formatSize(move.bytesTotal, locale)}`
}

/** Whether the home is still read-only because of this move. */
export function isRunning(move: HomeMoveSummary): boolean {
  return move.state === 'queued' || move.state === 'copying' || move.state === 'switched'
}

/** Whether the move can still be cancelled: once the home switched, going back is a move in the other direction. */
export function canCancel(move: HomeMoveSummary): boolean {
  return move.state === 'queued' || move.state === 'copying'
}
