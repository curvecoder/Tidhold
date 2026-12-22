// Simultaneous large transfers. MODE=upload: each virtual user sends a file of UPLOAD_MB in one PUT, as the web interface
// does, and sends it again as soon as it is stored (the server keeps the previous one as a version). MODE=download: each
// virtual user downloads the large file of one account, LARGE_FILE_MB, from several accounts so that the server reads
// different files. LEVELS is the number of transfers running at the same time.
import { SharedArray } from 'k6/data'
import { Counter, Trend } from 'k6/metrics'
import { randomBytes } from 'k6/crypto'
import exec from 'k6/execution'
import { Session, steppedOptions, listEnv, numberEnv, requiredEnv, summaryFiles, loadAccounts, encode } from './lib/tidhold.js'

const seed = new SharedArray('seed', () => [loadAccounts()])[0]
const mode = requiredEnv('MODE')
const uploadBytes = numberEnv('UPLOAD_MB', 64) * 1024 * 1024
const body = mode === 'upload' ? randomBytes(uploadBytes) : null
const transferred = new Counter('transfer_bytes')
const fileSeconds = new Trend('transfer_file_ms', true)

export const options = steppedOptions({
  exec: 'transfer',
  levels: listEnv('LEVELS', mode === 'upload' ? '1,2,4,8' : '1,2,4,8,16'),
  stepSeconds: numberEnv('STEP_SECONDS', 60),
  pauseSeconds: numberEnv('PAUSE_SECONDS', 10),
  metrics: ['transfer_bytes', 'transfer_file_ms', 'data_received', 'data_sent'],
  // A large file takes as long as the disk or the network needs: the latency target does not apply to it.
  latencyTarget: numberEnv('TRANSFER_TARGET_MS', 600000),
})

export function setup() {
  return { start: Date.now() }
}

export function transfer() {
  const id = exec.vu.idInTest
  if (mode === 'upload') {
    const session = Session.of(seed.accounts[id % seed.accounts.length], id)
    const response = session.request('PUT', `/api/files/content?path=${encode(`Uploads-${id}.bin`)}&overwrite=true`, body, {
      headers: { 'Content-Type': 'application/octet-stream' },
      tags: { name: 'upload' },
      timeout: '900s',
    })
    if (response.status === 200 || response.status === 201) {
      transferred.add(uploadBytes)
      fileSeconds.add(response.timings.duration)
    }
    return
  }
  const owners = Math.max(1, Math.min(seed.largeFileAccounts, seed.accounts.length))
  const session = Session.of(seed.accounts[id % owners], id)
  const response = session.request('GET', `/api/files/content?path=${encode('Videos/large.bin')}`, null, { tags: { name: 'download' }, responseType: 'none', timeout: '900s' })
  if (response.status === 200) {
    transferred.add(seed.largeFileMegabytes * 1024 * 1024)
    fileSeconds.add(response.timings.duration)
  }
}

export function handleSummary(data) {
  return summaryFiles(`${mode}`, data)
}
