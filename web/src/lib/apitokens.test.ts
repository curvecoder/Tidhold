import { describe, expect, it } from 'vitest'
import type { ApiToken } from './contracts'
import { translations } from './i18n.svelte'
import { allScopes, monitoringScope, networksText, newestFirst, offeredScopes, parseNetworks, scopeLabelKey, scopesText, serviceScopes, withScope } from './apitokens'

const token = (changes: Partial<ApiToken> = {}): ApiToken => ({
  id: '1',
  name: 'Backup',
  scopes: ['files:read'],
  networks: [],
  createdAt: '2026-12-01T10:00:00Z',
  expiresAt: '2027-03-01T10:00:00Z',
  lastUsedAt: null,
  ...changes,
})

describe('offeredScopes', () => {
  it('offeredScopes_WhenTheReaderIsAnAdministrator_ListsEveryRightInOrder', () => {
    expect(offeredScopes(true)).toEqual(['files:read', 'files:write', 'shares:read', 'chat:read', 'chat:write', 'status:read'])
  })

  it('offeredScopes_WhenTheReaderIsNotAnAdministrator_LeavesOutTheMonitoringRight', () => {
    expect(offeredScopes(false)).toEqual(['files:read', 'files:write', 'shares:read', 'chat:read', 'chat:write'])
  })

  it('serviceScopes_Always_AreTheTwoRightsOfTheChat', () => {
    expect(serviceScopes).toEqual(['chat:read', 'chat:write'])
  })
})

describe('withScope', () => {
  it('withScope_WhenARightIsTicked_KeepsTheCatalogueOrder', () => {
    expect(withScope(['chat:write'], 'files:read', true)).toEqual(['files:read', 'chat:write'])
  })

  it('withScope_WhenARightIsUnticked_RemovesIt', () => {
    expect(withScope(['files:read', 'chat:write'], 'files:read', false)).toEqual(['chat:write'])
  })

  it('withScope_WhenTheMonitoringRightIsTicked_ReplacesTheOthers', () => {
    expect(withScope(['files:read', 'chat:write'], monitoringScope, true)).toEqual([monitoringScope])
  })

  it('withScope_WhenAnotherRightIsTickedAfterMonitoring_DropsTheMonitoringRight', () => {
    expect(withScope([monitoringScope], 'files:read', true)).toEqual(['files:read'])
  })
})

describe('scopeLabelKey', () => {
  it.each(allScopes)('scopeLabelKey_WhenTheRightIs%s_NamesAnExistingTranslation', (scope) => {
    expect(translations.en[scopeLabelKey(scope)]).toBeTruthy()
    expect(translations.fr[scopeLabelKey(scope)]).toBeTruthy()
  })
})

describe('parseNetworks', () => {
  it('parseNetworks_WhenLinesHaveSpacesAndBlanks_ReturnsTheTrimmedNetworks', () => {
    expect(parseNetworks(' 192.168.1.0/24 \n\n\r\n10.0.0.0/8\n')).toEqual(['192.168.1.0/24', '10.0.0.0/8'])
  })

  it('parseNetworks_WhenThereIsNothing_ReturnsNoNetwork', () => {
    expect(parseNetworks('  \n ')).toEqual([])
  })

  it('parseNetworks_WhenANetworkIsRepeated_KeepsItOnce', () => {
    expect(parseNetworks('10.0.0.0/8\n10.0.0.0/8')).toEqual(['10.0.0.0/8'])
  })
})

describe('scopesText and networksText', () => {
  it('scopesText_WhenThereAreSeveralRights_JoinsThemWithCommas', () => {
    expect(scopesText(['files:read', 'chat:write'])).toBe('files:read, chat:write')
  })

  it('networksText_WhenThereIsNoNetwork_SaysAnyNetwork', () => {
    expect(networksText([])).toBe('any network')
  })

  it('networksText_WhenThereAreNetworks_ListsThem', () => {
    expect(networksText(['10.0.0.0/8', '192.168.1.0/24'])).toBe('10.0.0.0/8, 192.168.1.0/24')
  })
})

describe('newestFirst', () => {
  it('newestFirst_WhenTokensAreListed_PutsTheLatestCreatedFirst', () => {
    const older = token({ id: '1', name: 'Old' })
    const newer = token({ id: '2', name: 'New', createdAt: '2026-12-20T10:00:00Z' })

    expect(newestFirst([older, newer]).map((entry) => entry.name)).toEqual(['New', 'Old'])
  })
})
