import { expect, test } from 'vitest'
import { desktopIcons } from './desktopIcons'

test('the desktop application has the icons of the site', async () => {
  // After a change of an icon: npx vitest run src/lib/desktopIcons.test.ts --update
  await expect(desktopIcons()).toMatchFileSnapshot('../../../src/Tidhold.Sync.Desktop/Icons/icons.json')
})
