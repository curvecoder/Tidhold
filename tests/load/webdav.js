// WebDAV polling: each virtual user is a synchronisation client (a file manager or a phone application) that lists the
// root of its home and its Photos folder every POLL_SECONDS with PROPFIND Depth 1, signed in with an app password.
import { sleep } from 'k6'
import { SharedArray } from 'k6/data'
import exec from 'k6/execution'
import { steppedOptions, listEnv, numberEnv, summaryFiles, loadAccounts } from './lib/tidhold.js'
import { davPoll } from './lib/actions.js'

const seed = new SharedArray('seed', () => [loadAccounts()])[0]
const pollSeconds = numberEnv('POLL_SECONDS', 5)

export const options = steppedOptions({
  exec: 'poll',
  levels: listEnv('LEVELS', '10,25,50,100,200'),
  stepSeconds: numberEnv('STEP_SECONDS', 40),
  pauseSeconds: numberEnv('PAUSE_SECONDS', 10),
})

export function setup() {
  return { start: Date.now() }
}

export function poll() {
  const id = exec.vu.idInTest
  davPoll(seed.accounts[id % seed.accounts.length], id)
  sleep(pollSeconds)
}

export function handleSummary(data) {
  return summaryFiles('webdav', data)
}
