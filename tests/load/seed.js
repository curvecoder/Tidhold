// Seeds a new instance the way its people would: the administrator from the setup code with an authenticator app, then
// accounts invited by the administrator, each with documents, photos, a WebDAV app password and an open session. The first
// accounts also get a large file, and the first account public links. The result goes to <SEED_DIR>/accounts.json, which
// the scenarios read. Run once by scripts/Test-Load.ps1, before the data volume is kept as a template.
import { randomBytes } from 'k6/crypto'
import { Session, expectStatus, encode, totp, requiredEnv, numberEnv } from './lib/tidhold.js'
import { clientAddress, blocks } from './lib/clients.js'

const accountCount = numberEnv('ACCOUNTS', 50)
const documentsPerAccount = numberEnv('DOCUMENTS_PER_ACCOUNT', 30)
const largeFileAccounts = numberEnv('LARGE_FILE_ACCOUNTS', 10)
const largeFileMegabytes = numberEnv('LARGE_FILE_MB', 100)
const photoNames = requiredEnv('PHOTOS').split(',')
const photos = photoNames.map((name) => open(`/fixtures/${name}`, 'b'))
const passwordSuffix = 'Lq7-load'

export const options = { scenarios: { seed: { executor: 'shared-iterations', vus: 1, iterations: 1, maxDuration: '60m' } }, setupTimeout: '60m' }

function password() {
  // Random for each run and never reused: the instance is thrown away after the campaign.
  return `${Array.from(new Uint8Array(randomBytes(12))).map((byte) => byte.toString(16).padStart(2, '0')).join('')}-${passwordSuffix}`
}

function createAdministrator() {
  const admin = new Session(clientAddress(blocks.browsing, 249 * 250))
  const adminPassword = password()
  admin.refreshState()
  expectStatus(admin.json('POST', '/api/setup', { setupCode: requiredEnv('SETUP_CODE'), userName: 'admin', displayName: 'Load administrator', password: adminPassword }), [200, 201, 204], 'POST /api/setup')
  admin.refreshState()
  const key = expectStatus(admin.json('POST', '/api/account/authenticator/key', null), 200, 'authenticator key').json('sharedKey')
  expectStatus(admin.json('POST', '/api/account/authenticator/enable', { currentPassword: adminPassword, code: totp(key) }), 200, 'authenticator enable')
  admin.refreshState()
  return admin
}

function inviteAccount(admin, index) {
  const userName = `user${String(index).padStart(3, '0')}`
  const created = expectStatus(admin.json('POST', '/api/admin/users', { userName, displayName: `Person ${index}`, isAdministrator: false }), 201, 'create user')
  const token = created.json('link.token')
  const visitor = new Session(clientAddress(blocks.browsing, 248 * 250 + (index % 250)))
  visitor.refreshState()
  expectStatus(visitor.json('POST', '/api/auth/link', { token }), 200, 'open invitation')
  const secret = password()
  expectStatus(visitor.json('POST', '/api/auth/link/password', { token, newPassword: secret }), [200, 204], 'set password')
  const session = new Session(clientAddress(blocks.browsing, 247 * 250 + (index % 250)))
  expectStatus(session.signIn(userName, secret), 200, `sign in ${userName}`)
  return { userName, password: secret, session }
}

function upload(session, path, body) {
  return expectStatus(
    session.request('PUT', `/api/files/content?path=${encode(path)}&overwrite=true`, body, { headers: { 'Content-Type': 'application/octet-stream' }, timeout: '600s' }),
    [200, 201],
    `upload ${path}`,
  )
}

function document(index) {
  const line = `Line ${index} of a document written for the load test of Tidhold. `
  return line.repeat(30 + ((index * 37) % 600))
}

function fill(account, index) {
  const { session } = account
  for (const folder of ['Documents', 'Photos']) expectStatus(session.json('POST', '/api/files/folders', { path: folder }), [200, 201], `folder ${folder}`)
  for (let number = 0; number < documentsPerAccount; number++) upload(session, `Documents/note-${String(number).padStart(3, '0')}.txt`, document(number))
  photoNames.forEach((name, position) => upload(session, `Photos/${name}`, photos[position]))
  if (index < largeFileAccounts) {
    expectStatus(session.json('POST', '/api/files/folders', { path: 'Videos' }), [200, 201], 'folder Videos')
    upload(session, 'Videos/large.bin', randomBytes(largeFileMegabytes * 1024 * 1024))
  }
  // The thumbnails are made once here, as they would be after the first visit of a folder, so that the browsing scenario
  // measures what people see most of the time: thumbnails served from the cache.
  for (const name of photoNames) expectStatus(session.request('GET', `/api/files/thumbnail?path=${encode(`Photos/${name}`)}`, null, { timeout: '120s' }), 200, `thumbnail ${name}`)
  const appPassword = expectStatus(session.json('POST', '/api/account/app-passwords', { name: 'Load test', currentPassword: account.password }), 201, 'app password').json('password')
  return { userName: account.userName, password: account.password, appPassword, ...session.saved() }
}

function publicLinks(account) {
  const session = new Session(clientAddress(blocks.browsing, 246 * 250), account.cookies, account.xsrf)
  const expiresAt = new Date(Date.now() + 30 * 24 * 3600 * 1000).toISOString()
  const folder = expectStatus(session.json('POST', '/api/links', { path: 'Photos', expiresAt }), [200, 201], 'folder link').json('token')
  const file = largeFileAccounts > 0 ? expectStatus(session.json('POST', '/api/links', { path: 'Videos/large.bin', expiresAt }), [200, 201], 'file link').json('token') : ''
  return { folder, file }
}

export function setup() {
  const started = Date.now()
  const admin = createAdministrator()
  const accounts = []
  for (let index = 0; index < accountCount; index++) accounts.push(fill(inviteAccount(admin, index), index))
  return { accounts, links: publicLinks(accounts[0]), photos: photoNames, documentsPerAccount, largeFileAccounts, largeFileMegabytes, seconds: (Date.now() - started) / 1000 }
}

export default function () {
  // Everything happens in setup(), whose result handleSummary writes out.
}

export function handleSummary(data) {
  const seed = data.setup_data
  return {
    stdout: `Seeded ${seed.accounts.length} accounts in ${Math.round(seed.seconds)} s.\n`,
    [`${requiredEnv('SEED_DIR')}/accounts.json`]: JSON.stringify(seed, null, 1),
  }
}
