// Shared pieces of the k6 load scenarios (docs/operations/capacity.md). Every value a run may change comes from an
// environment variable that scripts/Test-Load.ps1 sets from its parameters.
import { clientAddress as simulatedAddress, blocks } from './clients.js'
import http from 'k6/http'
import { hmac } from 'k6/crypto'
import exec from 'k6/execution'

export const baseUrl = requiredEnv('TIDHOLD_URL')
export const p95Target = Number(__ENV.P95_TARGET_MS || 500)
export const errorTarget = Number(__ENV.ERROR_TARGET || 0.01)

export function requiredEnv(name) {
  const value = __ENV[name]
  if (!value) {
    throw new Error(`The environment variable ${name} is missing. Run the scenario through scripts/Test-Load.ps1.`)
  }
  return value
}

export function numberEnv(name, fallback) {
  return __ENV[name] === undefined || __ENV[name] === '' ? fallback : Number(__ENV[name])
}

export function listEnv(name, fallback) {
  return (__ENV[name] || fallback).split(',').map((item) => Number(item.trim())).filter((item) => item > 0)
}

// The server sits behind a reverse proxy in every supported installation. The load generator plays that proxy: it says the
// request came over HTTPS and from which client, so the server applies the rules it applies in production (secure cookies,
// limits per address). TLS itself is the proxy's work and is not measured.
export function clientAddress(id) {
  return simulatedAddress(blocks.browsing, id)
}

/** A browser of one person: its cookies and anti-forgery token, kept by hand because the cookies are marked Secure. */
export class Session {
  constructor(address, cookies = {}, xsrf = '') {
    this.address = address
    this.cookies = { ...cookies }
    this.xsrf = xsrf
  }

  static of(account, id) {
    return new Session(clientAddress(id), account.cookies, account.xsrf)
  }

  headers(extra = {}) {
    const headers = { 'X-Forwarded-Proto': 'https', 'X-Forwarded-For': this.address, ...extra }
    const cookie = Object.entries(this.cookies).map(([name, value]) => `${name}=${value}`).join('; ')
    if (cookie) headers.Cookie = cookie
    if (this.xsrf) headers['X-XSRF-TOKEN'] = this.xsrf
    return headers
  }

  keep(response) {
    for (const [name, values] of Object.entries(response.cookies || {})) {
      const value = values.length > 0 ? values[0].value : ''
      if (value) this.cookies[name] = value
      else delete this.cookies[name]
    }
    return response
  }

  request(method, path, body = null, params = {}) {
    const { headers = {}, ...rest } = params
    const response = http.request(method, `${baseUrl}${path}`, body, { headers: this.headers(headers), redirects: 0, ...rest })
    return this.keep(response)
  }

  json(method, path, value, params = {}) {
    const { headers = {}, ...rest } = params
    return this.request(method, path, value === null ? null : JSON.stringify(value), {
      headers: { 'Content-Type': 'application/json', Accept: 'application/json', ...headers },
      ...rest,
    })
  }

  refreshState() {
    const response = this.json('GET', '/api/auth/state', null, { tags: { name: 'state' } })
    expectStatus(response, 200, 'GET /api/auth/state')
    this.xsrf = response.json('antiforgeryToken')
    return response.json()
  }

  signIn(userName, password, params = {}) {
    this.refreshState()
    const response = this.json('POST', '/api/auth/sign-in', { userName, password, rememberMe: true }, params)
    if (response.status === 200) this.refreshState()
    return response
  }

  saved() {
    return { cookies: this.cookies, xsrf: this.xsrf }
  }
}

export function expectStatus(response, expected, what) {
  const allowed = Array.isArray(expected) ? expected : [expected]
  if (!allowed.includes(response.status)) {
    throw new Error(`${what} answered ${response.status}: ${String(response.body).slice(0, 300)}`)
  }
  return response
}

export function encode(path) {
  return encodeURIComponent(path)
}

// RFC 6238 code of an authenticator app, so that the seeding can open the two-factor session administration requires.
export function totp(sharedKey, now = Date.now()) {
  const key = base32(sharedKey.replace(/\s/g, '').toUpperCase())
  const counter = new Uint8Array(8)
  let step = Math.floor(now / 1000 / 30)
  for (let index = 7; index >= 0; index--) {
    counter[index] = step & 0xff
    step = Math.floor(step / 256)
  }
  const digest = hexBytes(hmac('sha1', key.buffer, counter.buffer, 'hex'))
  const offset = digest[digest.length - 1] & 0x0f
  const binary = ((digest[offset] & 0x7f) << 24) | (digest[offset + 1] << 16) | (digest[offset + 2] << 8) | digest[offset + 3]
  return String(binary % 1000000).padStart(6, '0')
}

function base32(text) {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
  const bytes = []
  let buffer = 0
  let bits = 0
  for (const character of text.replaceAll('=', '')) {
    buffer = (buffer << 5) | alphabet.indexOf(character)
    bits += 5
    if (bits >= 8) {
      bits -= 8
      bytes.push((buffer >> bits) & 0xff)
    }
  }
  return new Uint8Array(bytes)
}

function hexBytes(hex) {
  const bytes = []
  for (let index = 0; index < hex.length; index += 2) bytes.push(Number.parseInt(hex.slice(index, index + 2), 16))
  return bytes
}

/**
 * Scenarios that hold each load level for the same time, one after the other, with a pause between them. Every request
 * of a level carries the tag level=<n>, and a threshold on each tagged metric makes k6 report that level apart.
 */
export function steppedOptions({ exec: execName, levels, stepSeconds, pauseSeconds, arrivalRate = false, metrics = [], latencyTarget = p95Target }) {
  const scenarios = {}
  const thresholds = {}
  let start = 0
  for (const level of levels) {
    const name = `level_${level}`
    const common = { exec: execName, startTime: `${start}s`, tags: { level: String(level) }, gracefulStop: '10s' }
    scenarios[name] = arrivalRate
      ? { executor: 'constant-arrival-rate', rate: level, timeUnit: '1s', duration: `${stepSeconds}s`, preAllocatedVUs: level * 2, maxVUs: Math.max(level * 20, 20), ...common }
      : { executor: 'constant-vus', vus: level, duration: `${stepSeconds}s`, ...common }
    thresholds[`http_req_duration{level:${level}}`] = [`p(95)<${latencyTarget}`]
    thresholds[`http_req_failed{level:${level}}`] = [`rate<${errorTarget}`]
    thresholds[`http_reqs{level:${level}}`] = ['count>=0']
    thresholds[`iterations{level:${level}}`] = ['count>=0']
    for (const metric of metrics) thresholds[`${metric}{level:${level}}`] = thresholdOf(metric, latencyTarget)
    start += stepSeconds + pauseSeconds
  }
  return { scenarios, thresholds, summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)', 'count'], setupTimeout: '120s' }
}

export function levelOf() {
  return Number(exec.vu.metrics.tags.level || 0)
}

export function accountFor(accounts, offset = 0) {
  return accounts[(exec.vu.idInTest + offset) % accounts.length]
}

/** Writes the raw summary beside the other results and a short line per level on the console. */
export function summaryFiles(name, data) {
  const out = requiredEnv('OUT_DIR')
  const lines = [`${name}:`]
  for (const [metric, value] of Object.entries(data.metrics)) {
    if (!metric.startsWith('http_req_duration{level:')) continue
    const level = metric.slice('http_req_duration{level:'.length, -1)
    const failed = data.metrics[`http_req_failed{level:${level}}`]
    const requests = data.metrics[`http_reqs{level:${level}}`]
    lines.push(`  level ${level}: p95 ${Math.round(value.values['p(95)'])} ms, errors ${((failed ? failed.values.rate : 0) * 100).toFixed(2)} %, requests ${requests ? requests.values.count : 0}`)
  }
  return { stdout: lines.join('\n') + '\n', [`${out}/${name}-summary.json`]: JSON.stringify(data, null, 1) }
}

export function loadAccounts() {
  return JSON.parse(open(`${requiredEnv('SEED_DIR')}/accounts.json`))
}

// k6 accepts on each metric type only its own aggregation: the suffix of the name says which type the metric is.
function thresholdOf(metric, latencyTarget) {
  if (metric.endsWith('_ms')) return [`p(95)<${latencyTarget}`]
  if (metric.endsWith('_busy')) return ['rate>=0']
  return ['count>=0']
}
