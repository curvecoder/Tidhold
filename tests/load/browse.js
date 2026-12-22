// Browsing: each virtual user is one person in the web interface who opens a page every THINK_SECONDS. A page is the
// folder list with its thumbnails, a photo opened in the viewer, or a document. Thumbnails come from the cache, as they do
// after the first visit of a folder.
import { sleep } from 'k6'
import { SharedArray } from 'k6/data'
import exec from 'k6/execution'
import { Session, steppedOptions, listEnv, numberEnv, accountFor, summaryFiles, loadAccounts } from './lib/tidhold.js'
import { browsePage } from './lib/actions.js'

const seed = new SharedArray('seed', () => [loadAccounts()])[0]
const think = numberEnv('THINK_SECONDS', 5)

export const options = steppedOptions({
  exec: 'browse',
  levels: listEnv('LEVELS', '5,10,20,40,80,160'),
  stepSeconds: numberEnv('STEP_SECONDS', 40),
  pauseSeconds: numberEnv('PAUSE_SECONDS', 10),
})

export function setup() {
  return { start: Date.now() }
}

export function browse() {
  browsePage(Session.of(accountFor(seed.accounts), exec.vu.idInTest), seed, exec.vu.iterationInScenario)
  sleep(think)
}

export function handleSummary(data) {
  return summaryFiles('browse', data)
}
