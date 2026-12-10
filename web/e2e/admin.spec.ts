import { test, expect } from '@playwright/test'
import { openPage, signIn } from './helpers'

test('Admin adds and removes an alert recipient', async ({ page }) => {
  await signIn(page, 'admin@summitbilling.test')
  await openPage(page, 'Settings')

  const email = `e2e-${Date.now()}@example.com`
  await page.getByLabel('Email address').fill(email)
  await page.getByRole('button', { name: 'Add', exact: true }).click()
  const row = page.getByRole('listitem').filter({ hasText: email })
  await expect(row).toBeVisible()

  await row.getByRole('button', { name: 'Remove' }).click()
  await expect(row).toHaveCount(0)
})
