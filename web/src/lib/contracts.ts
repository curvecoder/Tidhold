/** Shapes of the API answers and requests, as the server writes them in JSON (camel case). */

export interface AccountProfile {
  userName: string
  displayName: string
  isAdministrator: boolean
  secondFactorUsed: boolean
}

export interface SignInState {
  antiforgeryToken: string
  setupRequired: boolean
  user: AccountProfile | null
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
  purpose: 'invitation' | 'password-reset'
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
}
