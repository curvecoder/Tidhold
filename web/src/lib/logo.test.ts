import { expect, test } from 'vitest'
import { logoSvg } from './logo'

test('the favicon is the logo of the side bar', async () => {
  // After a change of the logo: npx vitest run src/lib/logo.test.ts --update, then scripts/Render-AppIcons.ps1
  await expect(logoSvg()).toMatchFileSnapshot('../../public/favicon.svg')
})
