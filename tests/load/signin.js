// Sign-in bursts: LEVELS sign-ins started per second, each from its own address, with the right password. Every sign-in
// computes an Argon2id hash, and the server lets only Passwords:MaximumConcurrentHashes run at once. A sign-in that waits
// longer than Passwords:MaximumHashWait is answered 503, which this scenario counts apart from real failures.
import { SharedArray } from 'k6/data'
import { Counter, Rate, Trend } from 'k6/metrics'
import exec from 'k6/execution'
import { Session, clientAddress, steppedOptions, listEnv, numberEnv, summaryFiles, loadAccounts } from './lib/tidhold.js'

const seed = new SharedArray('seed', () => [loadAccounts()])[0]
const busy = new Rate('signin_busy')
const accepted = new Counter('signin_accepted')
const duration = new Trend('signin_ms', true)

export const options = steppedOptions({
  exec: 'signIn',
  levels: listEnv('LEVELS', '1,2,4,8,16'),
  stepSeconds: numberEnv('STEP_SECONDS', 30),
  pauseSeconds: numberEnv('PAUSE_SECONDS', 10),
  arrivalRate: true,
  metrics: ['signin_busy', 'signin_accepted', 'signin_ms'],
  latencyTarget: numberEnv('SIGNIN_TARGET_MS', 2000),
})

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
  }
}

export function handleSummary(data) {
  return summaryFiles('signin', data)
}
