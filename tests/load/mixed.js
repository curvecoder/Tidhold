// A household at work. For LEVELS people at once: every person browses the web interface and writes in the chat, half of
// them also have a synchronisation client polling over WebDAV, one in ten sends photos (each upload is followed by its
// thumbnail, made then), and one in twenty downloads a large file. The endurance run is this scenario held for one hour.
import { sleep } from 'k6'
import { SharedArray } from 'k6/data'
import { Trend } from 'k6/metrics'
import exec from 'k6/execution'
import { Session, listEnv, numberEnv, summaryFiles, loadAccounts, encode, p95Target, errorTarget } from './lib/tidhold.js'
import { clientAddress, blocks } from './lib/clients.js'
import { browsePage, davPoll, openConversations } from './lib/actions.js'

const seed = new SharedArray('seed', () => [loadAccounts()])[0]
const photo = open(`/fixtures/${seed.photos[0]}`, 'b')
const think = numberEnv('THINK_SECONDS', 5)
const poll = numberEnv('MIXED_POLL_SECONDS', 30)
const chatEvery = numberEnv('CHAT_SEND_SECONDS', 30)
const uploadEvery = numberEnv('UPLOAD_THINK_SECONDS', 20)
const downloadEvery = numberEnv('DOWNLOAD_THINK_SECONDS', 30)
const levels = listEnv('LEVELS', '5,10,20,40')
const stepSeconds = numberEnv('STEP_SECONDS', 60)
const pauseSeconds = numberEnv('PAUSE_SECONDS', 10)
const thumbnailMs = new Trend('new_thumbnail_ms', true)

const kinds = {
  browse: (people) => people,
  chat: (people) => people,
  dav: (people) => Math.ceil(people / 2),
  upload: (people) => Math.max(1, Math.floor(people / 10)),
  download: (people) => Math.max(1, Math.floor(people / 20)),
}

function buildOptions() {
  const scenarios = {}
  const thresholds = {}
  let start = 0
  for (const level of levels) {
    for (const [kind, count] of Object.entries(kinds)) {
      scenarios[`${kind}_${level}`] = {
        executor: 'constant-vus', vus: count(level), duration: `${stepSeconds}s`, startTime: `${start}s`, exec: kind, gracefulStop: '30s',
        tags: { level: String(level), kind },
      }
      thresholds[`http_req_duration{level:${level},kind:${kind}}`] = [kind === 'download' ? 'p(95)<600000' : `p(95)<${p95Target}`]
      thresholds[`http_req_failed{level:${level},kind:${kind}}`] = [`rate<${errorTarget}`]
      thresholds[`http_reqs{level:${level},kind:${kind}}`] = ['count>=0']
    }
    thresholds[`http_req_failed{level:${level}}`] = [`rate<${errorTarget}`]
    thresholds[`http_reqs{level:${level}}`] = ['count>=0']
    thresholds[`new_thumbnail_ms{level:${level}}`] = ['p(95)<10000']
    thresholds[`data_received{level:${level}}`] = ['count>=0']
    thresholds[`data_sent{level:${level}}`] = ['count>=0']
    start += stepSeconds + pauseSeconds
  }
  return { scenarios, thresholds, summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)', 'count'], setupTimeout: '300s' }
}

export const options = buildOptions()

export function setup() {
  return { start: Date.now(), conversations: openConversations(seed, clientAddress(blocks.browsing, 245 * 250)) }
}

function person() {
  const id = exec.vu.idInTest
  return { id, index: id % seed.accounts.length, session: Session.of(seed.accounts[id % seed.accounts.length], id) }
}

export function browse() {
  const { session } = person()
  browsePage(session, seed, exec.vu.iterationInScenario)
  sleep(think)
}

export function chat(data) {
  const { session, index } = person()
  const conversation = data.conversations[index]
  session.json('POST', `/api/chat/conversations/${conversation}/messages`, { text: `Message ${exec.vu.iterationInScenario} sent at ${Date.now()}` }, { tags: { name: 'chat-send' } })
  session.json('GET', `/api/chat/conversations/${conversation}/messages`, null, { tags: { name: 'chat-read' } })
  session.json('POST', `/api/chat/conversations/${conversation}/read`, {}, { tags: { name: 'chat-mark-read' } })
  sleep(chatEvery)
}

export function dav() {
  const { id, index } = person()
  davPoll(seed.accounts[index], id)
  sleep(poll)
}

export function upload() {
  const { session, id } = person()
  const path = `Photos/upload-${id}-${exec.vu.iterationInScenario}-${Date.now()}.jpg`
  const sent = session.request('PUT', `/api/files/content?path=${encode(path)}`, photo, { headers: { 'Content-Type': 'application/octet-stream' }, tags: { name: 'photo-upload' }, timeout: '300s' })
  if (sent.status === 200 || sent.status === 201) {
    const made = session.request('GET', `/api/files/thumbnail?path=${encode(path)}`, null, { tags: { name: 'new-thumbnail' }, timeout: '120s' })
    if (made.status === 200) thumbnailMs.add(made.timings.duration)
  }
  sleep(uploadEvery)
}

export function download() {
  const { id } = person()
  const owners = Math.max(1, Math.min(seed.largeFileAccounts, seed.accounts.length))
  const session = Session.of(seed.accounts[id % owners], id)
  session.request('GET', `/api/files/content?path=${encode('Videos/large.bin')}`, null, { tags: { name: 'download' }, responseType: 'none', timeout: '900s' })
  sleep(downloadEvery)
}

export function handleSummary(data) {
  return summaryFiles(__ENV.SUMMARY_NAME || 'mixed', data)
}
