import { test, expect } from '@playwright/test'
import { openPage, signIn } from './helpers'

test('Viewer reads claims but cannot change anything', async ({ page }) => {
  await signIn(page, 'viewer@summitbilling.test')
  await expect(page.getByRole('img', { name: 'Claims by status' })).toBeVisible()

  await openPage(page, 'Claims')
  await expect(page.getByText(/^\d+ claims$/)).toBeVisible()
  await page.getByRole('table').getByRole('link').first().click()
  await expect(page.getByRole('heading', { level: 1, name: /^CLM-/ })).toBeVisible()
  await expect(page.getByText('Patient details are hidden for your role.')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Change status' })).toHaveCount(0)

  await expect(page.locator('aside').getByRole('link', { name: 'Review', exact: true })).toHaveCount(0)
  await openPage(page, 'Settings')
  await expect(page.getByText('Settings are for admins')).toBeVisible()
})
