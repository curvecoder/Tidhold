// What one person or one program does in a single step, shared by the dedicated scenarios and the mixed one.
import http from 'k6/http'
import encoding from 'k6/encoding'
import { Session, baseUrl, encode, expectStatus } from './tidhold.js'
import { clientAddress, blocks } from './clients.js'

/** One page of the web interface, chosen by the iteration number: the home folder, Photos, a photo, or a document. */
export function browsePage(session, seed, iteration) {
  const page = iteration % 4
  session.json('GET', '/api/auth/state', null, { tags: { name: 'state' } })
  if (page === 0) {
    session.json('GET', '/api/files/list?path=', null, { tags: { name: 'list' } })
  } else if (page === 1) {
    session.json('GET', '/api/files/list?path=Photos', null, { tags: { name: 'list' } })
    // A browser loads the thumbnails of a folder six at a time over one HTTP/1.1 origin.
    http.batch(seed.photos.map((name) => ({
      method: 'GET',
      url: `${baseUrl}/api/files/thumbnail?path=${encode(`Photos/${name}`)}`,
      params: { headers: session.headers(), tags: { name: 'thumbnail' } },
    })))
  } else if (page === 2) {
    const photo = seed.photos[iteration % seed.photos.length]
    session.request('GET', `/api/files/media?path=${encode(`Photos/${photo}`)}`, null, { tags: { name: 'photo' }, responseType: 'none' })
  } else {
    session.json('GET', '/api/files/list?path=Documents', null, { tags: { name: 'list' } })
    const note = `Documents/note-${String(iteration % seed.documentsPerAccount).padStart(3, '0')}.txt`
    session.request('GET', `/api/files/content?path=${encode(note)}`, null, { tags: { name: 'document' } })
  }
}

const propfind = '<?xml version="1.0" encoding="utf-8"?><d:propfind xmlns:d="DAV:"><d:prop><d:getlastmodified/><d:getcontentlength/><d:resourcetype/><d:getetag/></d:prop></d:propfind>'

/** One round of a synchronisation client: PROPFIND Depth 1 on the home root and on Photos, signed in with an app password. */
export function davPoll(account, id) {
  const client = new Session(clientAddress(blocks.actions, id))
  const headers = { Authorization: `Basic ${encoding.b64encode(`${account.userName}:${account.appPassword}`)}`, Depth: '1', 'Content-Type': 'application/xml' }
  client.request('PROPFIND', '/dav/', propfind, { headers, tags: { name: 'propfind' } })
  client.request('PROPFIND', '/dav/Photos/', propfind, { headers, tags: { name: 'propfind' } })
}

/** Starts, for each account, a conversation with the next account, and returns the conversation of each account. */
export function openConversations(seed, address) {
  const first = new Session(address, seed.accounts[0].cookies, seed.accounts[0].xsrf)
  const people = expectStatus(first.json('GET', '/api/chat/people', null), 200, 'GET /api/chat/people').json()
  const list = Array.isArray(people) ? people : people.people
  const idOf = {}
  for (const person of list) idOf[person.displayName] = person.id
  // Account 0 does not see itself in the list: its id comes from the list seen by account 1.
  const second = new Session(address, seed.accounts[1].cookies, seed.accounts[1].xsrf)
  const seen = expectStatus(second.json('GET', '/api/chat/people', null), 200, 'GET /api/chat/people').json()
  for (const person of Array.isArray(seen) ? seen : seen.people) idOf[person.displayName] = person.id
  const conversations = []
  seed.accounts.forEach((account, index) => {
    const next = (index + 1) % seed.accounts.length
    const session = new Session(address, account.cookies, account.xsrf)
    const created = expectStatus(session.json('POST', '/api/chat/conversations', { userIds: [idOf[`Person ${next}`]] }), [200, 201], 'start a conversation')
    conversations.push(created.json('id'))
  })
  return conversations
}
