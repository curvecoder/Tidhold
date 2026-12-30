import type { Access } from './files'
/** Shapes of the API answers and requests, as the server writes them in JSON (camel case). */

export interface AccountProfile {
  userName: string
  displayName: string
  isAdministrator: boolean
  secondFactorUsed: boolean
  /** Interface language chosen by the user, or null to follow the browser. */
  language: string | null
}

export interface SignInState {
  antiforgeryToken: string
  setupRequired: boolean
  user: AccountProfile | null
  /** Optional modules switched on, such as 'chat' (ADR 0002). */
  modules?: string[]
}

export interface SignInResponse {
  result: 'signed-in' | 'second-factor-required'
}

export interface PasskeySummary {
  id: string
  name: string | null
  createdAt: string
}

export interface AccountSecurity {
  twoFactorEnabled: boolean
  recoveryCodesLeft: number
  passkeys: PasskeySummary[]
}

export interface AuthenticatorKey {
  sharedKey: string
  authenticatorUri: string
}

export interface RecoveryCodeList {
  recoveryCodes: string[]
}

export interface MemberGroup {
  id: string
  name: string
}

export interface AccountLinkDetails {
  /** administrator-recovery comes from tidholdctl recover-admin (ADR 0040). */
  purpose: 'invitation' | 'password-reset' | 'administrator-recovery'
  userName: string
  displayName: string
  expiresAt: string
}

export interface IssuedAccountLink {
  token: string
  expiresAt: string
}

export interface UserSummary {
  id: string
  userName: string
  displayName: string
  isAdministrator: boolean
  isDisabled: boolean
  invitationPending: boolean
  twoFactorEnabled: boolean
  passkeyCount: number
  lockedUntil: string | null
  /** The account's own limit: null follows the default, 0 means no limit. */
  quotaBytes: number | null
  /** The limit that applies, null when there is none. */
  limitBytes: number | null
  usedBytes: number
  /** The account's own requests per window, null when it follows the global limit. */
  requestLimit: number | null
  /** True for the account of a program, which writes in the chat with a token and never signs in (ADR 0041). */
  isServiceAccount: boolean
  /** API tokens the account holds. */
  apiTokenCount: number
}

/** A setting as the administration shows it (ADR 0024). A secret never carries its value. */
export type FileOnlyReason = 'data' | 'access' | 'programs' | 'destinations' | 'settings'

export interface SettingView {
  key: string
  kind: 'text' | 'number' | 'boolean' | 'duration' | 'list' | 'choice'
  value: string | null
  defaultValue: string | null
  source: 'default' | 'configuration' | 'administration'
  locked: boolean
  /** True when a change needs the password and second factor typed again. */
  sensitive: boolean
  /** Why a locked setting stays in the settings file. */
  lockReason: FileOnlyReason | null
  isSecret: boolean
  isSet: boolean
  appliesAtOnce: boolean
  waitsForRestart: boolean
  choices: string[]
}

export interface StorageUsage {
  usedBytes: number
  limitBytes: number | null
}

export interface DeletedAccountSummary {
  id: string
  userName: string
  displayName: string
  locationName: string | null
  sizeBytes: number
  deletedBy: string
  deletedAt: string
}

export interface DeletedAccountListing {
  accounts: DeletedAccountSummary[]
}

export interface CreatedUser {
  user: UserSummary
  link: IssuedAccountLink
}

export interface GroupMemberSummary {
  id: string
  userName: string
  displayName: string
}

export interface GroupSummary {
  id: string
  name: string
  members: GroupMemberSummary[]
}

export interface BlockedNetworkSummary {
  id: string
  network: string
  reason: string
  createdAt: string
  expiresAt: string | null
  /** True for a ban the server wrote after repeated sign-in lockouts (ADR 0039). */
  automatic: boolean
  /** Lockouts behind an automatic ban, null for an entry an administrator added. */
  lockouts: number | null
  /** Time within which those lockouts happened, in the server's TimeSpan form, such as 1.00:00:00. */
  lockoutWindow: string | null
}

/** The allowed networks lists of the administration (ADR 0039). */
/** Whether the server is in lockdown, started by tidholdctl lockdown (ADR 0040). */
export interface LockdownView {
  active: boolean
  startedAt: string | null
  startedBy: string | null
}

export interface AllowedNetworksView {
  administration: string[]
  /** True when the settings file names the administration networks, which then cannot be changed here. */
  administrationFromSettingsFile: boolean
  signedInArea: string[]
  /** The administrator's address as the server sees it, which a list must contain. */
  yourAddress: string
  maximumEntries: number
}

/** A file or a folder in a listing. */
export interface FileEntry {
  name: string
  isFolder: boolean
  size: number | null
  modifiedAt: string
}

/** The content of a folder, folders first. */
export interface FolderListing {
  path: string
  entries: FileEntry[]
  truncated: boolean
  access: Access
  /** Whether this is a share of one file: nothing can be added, renamed, moved or deleted here. */
  singleFile: boolean
  /** Whether the folder is protected for now: files can be added, and none can be changed or deleted. */
  protected: boolean
}

/** A folder whose files the server does not let anyone change (ADR 0076). */
export interface ProtectedFolder {
  id: string
  path: string
  createdAt: string
  /** Until when its files can be changed, or null while it is locked. */
  unlockedUntil: string | null
}

export interface ProtectedFolderList {
  folders: ProtectedFolder[]
  /** How long an unlock lasts. */
  unlockSeconds: number
}

/** A right given on a share, with the name of whom it was given to. */
export interface GrantSummary {
  kind: 'user' | 'group'
  id: string
  name: string
  right: 'read' | 'write' | 'manage'
}

/** A share as its owner and its managers see it. */
export interface ShareSummary {
  id: string
  ownerId: string
  path: string
  name: string
  isFile: boolean
  grants: GrantSummary[]
}

/** A share given to the signed-in user. */
export interface IncomingShare {
  id: string
  name: string
  isFile: boolean
  ownerName: string
  right: 'read' | 'write' | 'manage'
}

/** What a directory search found. */
export interface DirectoryResult {
  users: { id: string; displayName: string }[]
  groups: { id: string; name: string }[]
}

/** The people and groups to choose from when sharing. When the list is not complete, someone else is found by a search. */
export interface SharePeople extends DirectoryResult {
  isComplete: boolean
}

/** What the server allows when creating a public link. */
export interface LinkLimits {
  defaultDays: number
  maximumDays: number
  passwordMinimumLength: number
  passwordMaximumLength: number
  maximumDownloadLimit: number
  maximumDropMegabytes: number
}

/** A public link just created. Its token is shown this once. */
export interface LinkCreated {
  id: string
  token: string
  expiresAt: string
}

/** A public link of the signed-in user on the links page, expired ones included. */
export interface LinkOverviewEntry {
  id: string
  path: string
  name: string
  isFolder: boolean
  createdAt: string
  expiresAt: string
  /** Whether the expiry has passed, by the server's clock. */
  expired: boolean
  hasPassword: boolean
  downloadLimit: number | null
  downloads: number
  isDrop: boolean
  dropLimitBytes: number | null
  droppedBytes: number
}

/** Every public link of the signed-in user, at most the number the server allows, those that expire last. */
export interface LinkOverview {
  links: LinkOverviewEntry[]
  /** Whether the account has more links than the page shows. */
  truncated: boolean
  /** Whether the lockdown keeps every link from working until it is lifted (ADR 0040). */
  suspended: boolean
}

/** A public link of the signed-in user, without its token. */
export interface LinkSummary {
  id: string
  path: string
  name: string
  isFolder: boolean
  createdAt: string
  expiresAt: string
  hasPassword: boolean
  downloadLimit: number | null
  downloads: number
  /** Whether visitors send files into the folder instead of reading it. */
  isDrop: boolean
  dropLimitBytes: number | null
  droppedBytes: number
  /** Whether the lockdown keeps the link from working until it is lifted (ADR 0040). */
  suspended: boolean
}

/** File name extensions that have a thumbnail or a preview on this server. */
export interface PreviewCapabilities {
  thumbnailExtensions: string[]
  previewExtensions: string[]
  /** Extensions the browser shows or plays in place, with their content type. */
  mediaTypes: Record<string, string>
}

export interface StorageLocationSummary {
  id: string
  name: string
  rootPath: string
  isDefault: boolean
  available: boolean
  homeCount: number
}

export type HomeMoveState = 'queued' | 'copying' | 'switched' | 'done' | 'failed' | 'cancelled'

export interface HomeMoveSummary {
  id: string
  userId: string
  userName: string | null
  sourceLocation: string
  targetLocation: string
  state: HomeMoveState
  bytesTotal: number
  bytesCopied: number
  error: string | null
  oldCopyKept: boolean
  requestedAt: string
  finishedAt: string | null
}

export interface HomeMoveList {
  refreshMilliseconds: number
  moves: HomeMoveSummary[]
}

export interface FileVersion {
  id: string
  size: number
  modifiedAt: string
  replacedBy: string
  replacedAt: string
  expiresAt: string
}

export interface FileVersionListing {
  enabled: boolean
  retentionDays: number
  versions: FileVersion[]
}

export interface TrashEntry {
  id: string
  name: string
  /** Path it had in the home, or null for a calendar or an address book. */
  path: string | null
  isFolder: boolean
  size: number
  deletedBy: string
  deletedAt: string
  expiresAt: string
  kind: 'file' | 'folder' | 'calendar' | 'addressbook'
  /** Events of a calendar or contacts of an address book, null for a file or a folder. */
  count: number | null
}

/** A file or folder whose name holds the searched text, in the home (share null) or in a folder shared with the user. */
export interface SearchResult {
  share: string | null
  shareName: string | null
  ownerName: string | null
  path: string
  name: string
  isFolder: boolean
  size: number | null
  modifiedAt: string
}

export interface SearchAnswer {
  results: SearchResult[]
  truncated: boolean
}

export interface TrashListing {
  retentionDays: number
  /** The newest entries, or those the filter found. */
  items: TrashEntry[]
  /** Whether there are more, older, that are not listed. */
  truncated: boolean
}

export interface RestoredEntry {
  /** Path in the home, or null for a calendar or an address book. */
  path: string | null
  kind: TrashEntry['kind']
  /** Name it came back under, with a number when its own was taken. */
  name: string
}

export interface HealthCheckView {
  name: string
  status: 'Healthy' | 'Degraded' | 'Unhealthy'
  description: string | null
}

export interface UpdateFailure {
  failedVersion: string
  runningVersion: string
  at: string
}

export interface Diagnostics {
  version: string
  startedAt: string
  runtime: string
  operatingSystem: string
  memoryBytes: number
  dataDirectory: string
  checks: HealthCheckView[]
  proxy: { clientAddress: string; scheme: string; forwarding: 'applied' | 'ignored' | 'direct'; knownProxies: number; knownNetworks: number }
  previews: {
    thumbnailSandbox: boolean
    officePreviews: boolean
    /** The last thumbnail or document preview that failed for a reason of the server, since it started. */
    lastFailure: { at: string; kind: 'document' | 'thumbnail'; reason: string } | null
  }
  channels: string[]
  recentErrors: number
  lastUpdateFailure: UpdateFailure | null
  lastBackup: BackupStatus | null
}

/** The last run of tidholdctl backup, read from the status it leaves beside the database (ADR 0050). */
export interface BackupStatus {
  finishedAt: string
  result: 'succeeded' | 'failed' | 'check-failed'
  copy: string | null
  destination: string | null
  sizeBytes: number
  copiedBytes: number
  lastSuccessAt: string | null
  problem: string | null
  scheduleOffAt: string | null
}

export interface ChannelResult {
  channel: string
  error: string | null
}

/** Whether a person is there, or null when they hide it or are outside the reader's directory (ADR 0038). */
export type Presence = 'online' | 'away' | 'offline' | null

/** Another account, as the reader may see it. */
export interface ChatPerson {
  id: string
  displayName: string
  presence: Presence
  /** True for the account of a program, such as Home Assistant (ADR 0041). It has no presence. */
  isService: boolean
}

/** The people the reader may write to, and the groups the reader is in. */
export interface ChatDirectory {
  people: ChatPerson[]
  groups: MemberGroup[]
}

/** A written message, or a notice of a change of members that the interface words in the reader's language. */
export type ChatMessageKind = 'text' | 'left' | 'rejoined' | 'removed' | 'invited'

/**
 * A message as the reader sees it. AuthorName is null once the author's account is deleted. For a notice, the author is
 * the person who acted and the subject the person removed or invited.
 */
export interface ChatMessage {
  id: number
  conversationId: string
  authorName: string | null
  text: string
  sentAt: string
  mine: boolean
  kind: ChatMessageKind
  subjectName: string | null
  /** True when the reader is the person the notice is about. */
  aboutMe: boolean
}

/** A conversation in the reader's list. */
export interface ConversationSummary {
  id: string
  title: string | null
  members: ChatPerson[]
  lastMessage: ChatMessage | null
  unread: number
  /** False for a conversation between two people, which can only be hidden. */
  isGroup: boolean
  /** True when the reader started it, and so may remove members. */
  isCreator: boolean
}

/** A group conversation the reader left and may come back to. */
export interface LeftConversation {
  id: string
  title: string | null
  members: ChatPerson[]
  leftAt: string | null
}

/** A page of messages, oldest first. */
export interface MessagePage {
  messages: ChatMessage[]
  hasMore: boolean
}

/** An app password as listed: never the password itself (ADR 0027). */
export interface AppPassword {
  id: string
  name: string
  createdAt: string
  lastUsedAt: string | null
  /** The only folder of the account it opens, or null when it opens all the files (ADR 0044). */
  folder: string | null
  /** Whether that folder was deleted or replaced since: the password then opens nothing. */
  folderDetached: boolean
  /** What it opens: the files, or the calendars and contacts (ADR 0045). */
  scope: 'files' | 'calendars'
}

/** A new app password, with the password shown this once. */
export interface CreatedAppPassword extends AppPassword {
  password: string
}

/** A calendar or an address book the account owns, with its address for clients and the rights it gave (ADR 0045). */
export interface OwnedCollection {
  id: string
  kind: 'calendar' | 'addressbook'
  name: string
  /** Color clients show, #RRGGBB or #RRGGBBAA, or null. */
  color: string | null
  /** Path of its address, from the root of the site. */
  href: string
  grants: GrantSummary[]
}

/** A calendar or an address book another account shares with this one. */
export interface SharedCollection {
  id: string
  kind: 'calendar' | 'addressbook'
  name: string
  ownerName: string
  right: 'read' | 'write'
  href: string
}

/** An object of an imported file that the server did not store, and why. */
export interface ImportRefusal {
  /** Its rank in the file, from 1. */
  position: number
  /** The name of the card or the summary of the event, empty when it has none. */
  label: string
  reason: string
}

/** What an import of an .ics or a .vcf file did. */
export interface ImportReport {
  imported: number
  /** Objects replaced because the collection held their UID. */
  updated: number
  /** Objects the collection already held word for word, left as they were. */
  unchanged: number
  refusedCount: number
  /** The first refused objects, at most 20. */
  refused: ImportRefusal[]
  /** Why the import stopped before the end of the file, or null. */
  stopped: 'collection-full' | 'quota' | null
  notImported: number
}

/** The calendars and address books of the account, and the ones shared with it. */
export interface CollectionList {
  owned: OwnedCollection[]
  shared: SharedCollection[]
}

/** An API token as listed: never the token itself (ADR 0041). */
export interface ApiToken {
  id: string
  name: string
  /** The rights it carries, such as files:read. */
  scopes: string[]
  /** The networks it works from, in CIDR form. Empty means any network. */
  networks: string[]
  createdAt: string
  expiresAt: string
  lastUsedAt: string | null
}

/** A new API token, with the token shown this once. */
export interface CreatedApiToken {
  id: string
  name: string
  token: string
  scopes: string[]
  networks: string[]
  createdAt: string
  expiresAt: string
}

/** One entry of the activity feed (ADR 0034). */
export interface ActivityEntry {
  id: number
  /** shared, files-added, drop-received, link-expiring, setting-changed, allowed-networks-changed, address-banned, lockdown-started, lockdown-lifted, administrator-recovered, or an end of a share: share-ended, own-share-ended, share-person-removed, shared-entry-deleted or own-shared-entry-deleted. A kind the interface does not know yet is shown in general terms. */
  kind: string
  actor: string | null
  target: string
  count: number
  createdAt: string
  read: boolean
  /** The person or group removed from a share, or null. */
  person: string | null
}

/** The newest entries and the number of unread ones. */
export interface ActivityFeed {
  entries: ActivityEntry[]
  unread: number
}

/** Where the user's digests go, and which channels the server can use. */
export interface ActivityDelivery {
  /** The confirmed address digests are e-mailed to. */
  email: string | null
  /** An address waiting for the code mailed to it. */
  pendingEmail: string | null
  ntfyTopic: string | null
  emailAvailable: boolean
  ntfyAvailable: boolean
  ntfyTopicMinimumLength: number
}
