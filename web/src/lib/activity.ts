import type { ActivityEntry } from './contracts'

/**
 * How often an open tab asks for the number of unread entries. It is not a server setting: it only decides how soon the
 * badge of this tab follows, and each request is one small count.
 */
export const activityRefreshMilliseconds = 3 * 60 * 1000

type Translate = (key: string, values?: Record<string, string | number>) => string
type TranslateCount = (key: string, count: number, values?: Record<string, string | number>) => string

/** Names of the allowed networks lists, as the server writes them in the target of an entry (ADR 0039). */
const allowedNetworkLists = ['administration', 'signed-in-area']

/** The sentence an entry is shown as, in the reader's language. */
export function activitySentence(entry: ActivityEntry, t: Translate, tn: TranslateCount): string {
  const actor = entry.actor ?? t('activity.someone')
  const values = { actor, target: entry.target, person: entry.person ?? '' }
  switch (entry.kind) {
    case 'shared':
      return t('activity.shared', values)
    case 'share-ended':
    case 'own-share-ended':
    case 'share-person-removed':
      return t(`activity.${entry.kind}`, values)
    case 'shared-entry-deleted':
    case 'own-shared-entry-deleted':
      // Without a name, the entry was only found missing.
      return t(entry.actor === null ? `activity.${entry.kind}.unknown` : `activity.${entry.kind}`, values)
    case 'files-added':
      return tn('activity.files-added', entry.count, values)
    case 'file-changed':
      return t('activity.file-changed', values)
    case 'protected-change-refused':
      // Without a name, a device or a program of the reader's own account tried.
      return entry.actor === null ? t('activity.protected-change-refused.own', values) : t('activity.protected-change-refused', values)
    case 'drop-received':
      return tn('activity.drop-received', entry.count, values)
    case 'link-expiring':
      return t('activity.link-expiring', values)
    case 'setting-changed':
      return t('activity.setting-changed', values)
    case 'allowed-networks-changed':
      // The target names the list. A list the interface does not know yet is shown in general terms.
      return allowedNetworkLists.includes(entry.target) ? t(`activity.allowed-networks-changed.${entry.target}`, values) : t('activity.other', values)
    case 'address-banned':
      return t('activity.address-banned', values)
    case 'lockdown-started':
      return t('activity.lockdown-started', values)
    case 'lockdown-lifted':
      return t('activity.lockdown-lifted', values)
    case 'administrator-recovered':
      return t('activity.administrator-recovered', values)
    default:
      // A kind added to the server before the interface knows it is still shown, without its details.
      return t('activity.other', values)
  }
}

/** Fills an array with random bytes. */
export type RandomFill = (bytes: Uint8Array<ArrayBuffer>) => Uint8Array<ArrayBuffer>

const topicAlphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'

// The largest multiple of the alphabet's size that fits in a byte: bytes from it up are drawn again, so that every
// character is as likely as the others.
const fullRange = 256 - (256 % topicAlphabet.length)

/**
 * A random ntfy topic of letters and digits. Anyone who knows a topic of a public ntfy server can read what is posted to
 * it, so it comes from the browser's cryptographic generator.
 */
export function randomTopic(length: number, fill: RandomFill = (bytes) => crypto.getRandomValues(bytes)): string {
  let topic = ''
  while (topic.length < length) {
    for (const byte of fill(new Uint8Array(length))) {
      if (byte < fullRange && topic.length < length) {
        topic += topicAlphabet[byte % topicAlphabet.length]
      }
    }
  }

  return topic
}
