// Folder archives and public links. Every other iteration, a virtual user downloads the Photos folder of their account as a zip
// archive, built on the fly by the server. The other iterations play a visitor without an account who opens a public link to a
// folder: the page, its thumbnails and one photo, then the whole folder as an archive.
import http from 'k6/http'
import { sleep } from 'k6'
import { SharedArray } from 'k6/data'
import { Counter } from 'k6/metrics'
import exec from 'k6/execution'
import { Session, clientAddress, steppedOptions, listEnv, numberEnv, summaryFiles, loadAccounts, encode, baseUrl } from './lib/tidhold.js'

const seed = new SharedArray('seed', () => [loadAccounts()])[0]
const think = numberEnv('THINK_SECONDS', 5)
const archived = new Counter('archives_completed')
const levels = listEnv('LEVELS', '1,2,4,8,16')

const stepped = steppedOptions({
  exec: 'share',
  levels,
  stepSeconds: numberEnv('STEP_SECONDS', 40),
  pauseSeconds: numberEnv('PAUSE_SECONDS', 10),
  metrics: ['archives_completed', 'data_received'],
})
for (const level of levels) {
  stepped.thresholds[`http_req_duration{level:${level},name:archive}`] = ['p(95)<600000']
  stepped.thresholds[`http_req_duration{level:${level},name:link-page}`] = [`p(95)<${numberEnv('P95_TARGET_MS', 500)}`]
}
export const options = stepped

export function setup() {
  return { start: Date.now() }
}

function count(response) {
  if (response.status === 200) archived.add(1)
}

export function share() {
  const id = exec.vu.idInTest
  if ((id + exec.vu.iterationInScenario) % 2 === 0) {
    const session = Session.of(seed.accounts[id % seed.accounts.length], id)
    count(session.request('GET', '/api/files/archive?path=Photos', null, { tags: { name: 'archive' }, responseType: 'none', timeout: '600s' }))
  } else {
    const visitor = new Session(clientAddress(id + 2000))
    const link = `/s/${encodeURIComponent(seed.links.folder)}`
    visitor.request('GET', link, null, { tags: { name: 'link-page' } })
    http.batch(seed.photos.map((name) => ({
      method: 'GET',
      url: `${baseUrl}${link}/thumbnail?path=${encode(name)}`,
      params: { headers: visitor.headers(), tags: { name: 'link-thumbnail' } },
    })))
    visitor.request('GET', `${link}/download?path=${encode(seed.photos[0])}`, null, { tags: { name: 'link-photo' }, responseType: 'none' })
    count(visitor.request('GET', `${link}/archive`, null, { tags: { name: 'archive' }, responseType: 'none', timeout: '600s' }))
  }
  sleep(think)
}

export function handleSummary(data) {
  return summaryFiles('sharing', data)
}
