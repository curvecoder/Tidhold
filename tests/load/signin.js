// Sign-in bursts: LEVELS sign-ins started per second, each from its own address, with the right password. Every sign-in
// computes an Argon2id hash, and the server lets only Passwords:MaximumConcurrentHashes run at once. A sign-in that waits
// longer than Passwords:MaximumHashWait is answered 503, which this scenario counts and times apart from real failures.
// During each level one person keeps browsing their documents folder, to see whether the burst slows down everyone else.
import { sleep } from 'k6'
import { SharedArray } from 'k6/data'
import { Counter, Rate, Trend } from 'k6/metrics'
import exec from 'k6/execution'
import { Session, clientAddress, steppedOptions, listEnv, numberEnv, summaryFiles, loadAccounts } from './lib/tidhold.js'

const seed = new SharedArray('seed', () => [loadAccounts()])[0]
const busy = new Rate('signin_busy')
const accepted = new Counter('signin_accepted')
const failed = new Counter('signin_failed')
const duration = new Trend('signin_ms', true)
const rejectedDuration = new Trend('signin_rejected_ms', true)
const browseDuration = new Trend('signin_browse_ms', true)
const levels = listEnv('LEVELS', '1,2,4,8,16')
const stepSeconds = numberEnv('STEP_SECONDS', 30)
const pauseSeconds = numberEnv('PAUSE_SECONDS', 10)
const browseSeconds = numberEnv('BROWSE_PROBE_SECONDS', 0.5)

export const options = withBrowseProbe(steppedOptions({
  exec: 'signIn',
  levels,
  stepSeconds,
  pauseSeconds,
  arrivalRate: true,
  metrics: ['signin_busy', 'signin_accepted', 'signin_failed', 'signin_ms', 'signin_rejected_ms', 'signin_browse_ms'],
  latencyTarget: numberEnv('SIGNIN_TARGET_MS', 2000),
}))

// One browsing person beside each level, started and stopped with it and tagged with its level.
function withBrowseProbe(options) {
  for (const level of levels) {
    const signIns = options.scenarios[`level_${level}`]
    options.scenarios[`browse_${level}`] = { executor: 'constant-vus', vus: 1, duration: `${stepSeconds}s`, exec: 'browse', startTime: signIns.startTime, tags: signIns.tags, gracefulStop: '10s' }
  }
  return options
}

export function setup() {
  return { start: Date.now() }
}

export function signIn() {
  const account = seed.accounts[exec.scenario.iterationInTest % seed.accounts.length]
  const session = new Session(clientAddress(exec.scenario.iterationInTest + 1000))
  session.refreshState()
  const response = session.json('POST', '/api/auth/sign-in', { userName: account.userName, password: account.password, rememberMe: false }, { tags: { name: 'sign-in' } })
  busy.add(response.status === 503)
  if (response.status === 200) {
    accepted.add(1)
    duration.add(response.timings.duration)
  } else if (response.status === 503) {
    rejectedDuration.add(response.timings.duration)
  } else {
    failed.add(1)
  }
}

export function browse() {
  const response = Session.of(seed.accounts[0], 0).json('GET', '/api/files/list?path=Documents', null, { tags: { name: 'browse' } })
  browseDuration.add(response.timings.duration)
  sleep(browseSeconds)
}

export function handleSummary(data) {
  return summaryFiles('signin', data)
}
