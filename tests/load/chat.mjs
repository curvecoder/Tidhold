// Chat presence and delivery. k6 cannot read a Server-Sent Events stream as it arrives without an extension, so this part
// runs in Node.js (no package needed). For each level of LEVELS connected users, it opens that many event streams (one per
// browser tab, up to four per account), makes each connected account write in its group conversation every
// CHAT_SEND_SECONDS, and measures how long each message takes to reach every open stream of the group.
// Started by scripts/Test-Load.ps1, which passes every value through the environment.
import { readFileSync, writeFileSync } from 'node:fs'
import { setTimeout as delay } from 'node:timers/promises'
import { randomInt, randomUUID } from 'node:crypto'
import { clientAddress, blocks } from './lib/clients.js'

function env(name, fallback) {
  const value = process.env[name]
  if (value !== undefined && value !== '') return value
  if (fallback === undefined) throw new Error(`The environment variable ${name} is missing. Run the scenario through scripts/Test-Load.ps1.`)
  return fallback
}

const baseUrl = env('TIDHOLD_URL')
const seed = JSON.parse(readFileSync(`${env('SEED_DIR')}/accounts.json`, 'utf8'))
const outDir = env('OUT_DIR')
const levels = env('LEVELS', '10,25,50,100,200').split(',').map(Number).filter((level) => level > 0)
const stepSeconds = Number(env('STEP_SECONDS', '60'))
const pauseSeconds = Number(env('PAUSE_SECONDS', '10'))
const sendSeconds = Number(env('CHAT_SEND_SECONDS', '20'))
const groupSize = Number(env('GROUP_SIZE', '5'))
const heartbeatSeconds = Number(env('HEARTBEAT_SECONDS', '60'))
const streamsPerAccount = Number(env('STREAMS_PER_ACCOUNT', '4'))
const drainSeconds = Number(env('DRAIN_SECONDS', '5'))

function headers(account, address, extra = {}) {
  const cookie = Object.entries(account.cookies).map(([name, value]) => `${name}=${value}`).join('; ')
  return { Cookie: cookie, 'X-XSRF-TOKEN': account.xsrf, 'X-Forwarded-Proto': 'https', 'X-Forwarded-For': address, ...extra }
}

async function call(account, address, method, path, body) {
  const response = await fetch(`${baseUrl}${path}`, {
    method,
    headers: headers(account, address, body === undefined ? {} : { 'Content-Type': 'application/json' }),
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  const text = await response.text()
  return { status: response.status, json: () => JSON.parse(text), text }
}

async function peopleIds() {
  const ids = {}
  for (const account of seed.accounts.slice(0, 2)) {
    const answer = await call(account, clientAddress(blocks.chat, 0), 'GET', '/api/chat/people')
    if (answer.status !== 200) throw new Error(`GET /api/chat/people answered ${answer.status}`)
    for (const person of answer.json().people) ids[person.displayName] = person.id
  }
  return ids
}

/** One group conversation per GROUP_SIZE accounts, started by the first of them. */
async function openGroups() {
  const ids = await peopleIds()
  const groupOf = []
  for (let first = 0; first < seed.accounts.length; first += groupSize) {
    const members = []
    for (let index = first + 1; index < Math.min(first + groupSize, seed.accounts.length); index++) members.push(ids[`Person ${index}`])
    const answer = await call(seed.accounts[first], clientAddress(blocks.chat, 1), 'POST', '/api/chat/conversations', { title: `Load group ${first / groupSize}`, userIds: members })
    if (answer.status !== 200 && answer.status !== 201) throw new Error(`Starting a group answered ${answer.status}: ${answer.text}`)
    const id = answer.json().id
    for (let index = first; index < Math.min(first + groupSize, seed.accounts.length); index++) groupOf[index] = id
  }
  return groupOf
}

function percentile(values, share) {
  if (values.length === 0) return null
  const sorted = [...values].sort((left, right) => left - right)
  return sorted[Math.min(sorted.length - 1, Math.ceil(share * sorted.length) - 1)]
}

/**
 * Reads the event stream of one browser tab until it is aborted, and records the delay of every load message it receives.
 * The server closes a stream after Chat:StreamLifetime. A browser then opens a new one at once, and so does this reader.
 */
async function listen(stream, onMessage) {
  while (!stream.abort.signal.aborted) {
    try {
      const response = await fetch(`${baseUrl}/api/chat/events`, {
        headers: headers(stream.account, stream.address, { Accept: 'text/event-stream' }),
        signal: stream.abort.signal,
      })
      stream.status = response.status
      if (response.status !== 200) return
      stream.open = true
      stream.connections = (stream.connections || 0) + 1
      const decoder = new TextDecoder()
      let buffer = ''
      for await (const chunk of response.body) {
        buffer += decoder.decode(chunk, { stream: true })
        let end
        while ((end = buffer.indexOf('\n\n')) >= 0) {
          const block = buffer.slice(0, end)
          buffer = buffer.slice(end + 2)
          const data = block.split('\n').filter((line) => line.startsWith('data:')).map((line) => line.slice(5).trim()).join('\n')
          if (block.includes('event: message') && data) onMessage(JSON.parse(data))
        }
      }
    } catch (error) {
      // Aborting the stream at the end of a level ends the read with an AbortError: that is the normal way out. Any other
      // error is a broken stream: it is counted, and the reader opens a new stream as a browser would.
      if (error.name === 'AbortError') return
      stream.broken = (stream.broken || 0) + 1
      await delay(1000)
    }
  }
}

async function runLevel(level, groupOf) {
  const streamCount = Math.min(level, seed.accounts.length * streamsPerAccount)
  const streams = []
  for (let index = 0; index < streamCount; index++) {
    const accountIndex = index % seed.accounts.length
    streams.push({ accountIndex, account: seed.accounts[accountIndex], address: clientAddress(blocks.chat, 250 + index), abort: new AbortController(), open: false })
  }
  const sent = new Map()
  const latencies = []
  let delivered = 0
  const readers = streams.map((stream) => listen(stream, (message) => {
    const match = /^load:(\d+):([0-9a-f-]+)$/.exec(message.text || '')
    if (!match || !sent.has(match[2])) return
    delivered++
    latencies.push(Date.now() - Number(match[1]))
  }))
  const openDeadline = Date.now() + 30000
  while (Date.now() < openDeadline && streams.some((stream) => !stream.open && stream.status === undefined)) await delay(100)

  const connected = streams.filter((stream) => stream.open)
  const listenersOfGroup = new Map()
  for (const stream of connected) {
    const group = groupOf[stream.accountIndex]
    listenersOfGroup.set(group, (listenersOfGroup.get(group) || 0) + 1)
  }
  const senders = [...new Set(connected.map((stream) => stream.accountIndex))]
  const sendTimes = []
  let sendErrors = 0
  let expected = 0
  const stopAt = Date.now() + stepSeconds * 1000

  async function sender(accountIndex) {
    const account = seed.accounts[accountIndex]
    const address = clientAddress(blocks.chat, (accountIndex % 240) + 9)
    // Spread the first messages over one interval so that the accounts do not all write in the same second.
    await delay(randomInt(sendSeconds * 1000 + 1))
    let nextHeartbeat = Date.now()
    while (Date.now() < stopAt) {
      if (Date.now() >= nextHeartbeat) {
        await call(account, address, 'POST', '/api/chat/heartbeat', {})
        nextHeartbeat = Date.now() + heartbeatSeconds * 1000
      }
      const id = randomUUID()
      const started = Date.now()
      sent.set(id, started)
      const answer = await call(account, address, 'POST', `/api/chat/conversations/${groupOf[accountIndex]}/messages`, { text: `load:${started}:${id}` })
      sendTimes.push(Date.now() - started)
      if (answer.status === 201 || answer.status === 200) expected += listenersOfGroup.get(groupOf[accountIndex]) || 0
      else sendErrors++
      await delay(sendSeconds * 1000)
    }
  }

  await Promise.all(senders.map(sender))
  await delay(drainSeconds * 1000)
  for (const stream of streams) stream.abort.abort()
  await Promise.all(readers)
  return {
    level,
    streams: streamCount,
    connected: connected.length,
    openFailures: streams.filter((stream) => !stream.open).length,
    broken: streams.reduce((total, stream) => total + (stream.broken || 0), 0),
    reconnections: streams.reduce((total, stream) => total + Math.max(0, (stream.connections || 0) - 1), 0),
    accounts: senders.length,
    messages: sent.size,
    sendErrors,
    expected,
    delivered,
    deliveryP50: percentile(latencies, 0.5),
    deliveryP95: percentile(latencies, 0.95),
    deliveryP99: percentile(latencies, 0.99),
    sendP95: percentile(sendTimes, 0.95),
  }
}

const start = Date.now()
const groupOf = await openGroups()
const results = []
for (const level of levels) {
  const levelStart = Date.now()
  const result = await runLevel(level, groupOf)
  result.start = levelStart
  result.end = Date.now()
  results.push(result)
  console.log(`chat level ${level}: ${result.connected}/${result.streams} streams, delivery p95 ${result.deliveryP95} ms, ${result.delivered}/${result.expected} delivered, ${result.sendErrors} send errors`)
  await delay(pauseSeconds * 1000)
}
writeFileSync(`${outDir}/chat-summary.json`, JSON.stringify({ start, levels: results }, null, 1))
