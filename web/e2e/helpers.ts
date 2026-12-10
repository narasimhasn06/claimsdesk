import { expect, type Page } from '@playwright/test'
import * as OTPAuth from 'otpauth'

export const BASE_URL = 'http://127.0.0.1:4173'

/** The seeded users' password (SEED_DEFAULT_PASSWORD). Never committed: CI makes a throw-away one. */
const password = process.env.E2E_PASSWORD ?? ''

/** Authenticator keys shown at first sign-in, kept for this run only. */
const keys = new Map<string, string>()

const totp = (key: string) => new OTPAuth.TOTP({ secret: OTPAuth.Secret.fromBase32(key) }).generate()

/** Signs in through the login page, including two-step sign-in for Admin and Biller. */
export async function signIn(page: Page, email: string) {
  if (!password) throw new Error("Set E2E_PASSWORD to the seeded users' password (SEED_DEFAULT_PASSWORD in .env).")
  await page.goto('/login')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()

  const dashboard = page.getByRole('heading', { level: 1, name: 'Dashboard' })
  const setup = page.getByText("Can't scan? Enter this key:")
  const verify = page.getByText('Enter the 6-digit code')
  await expect(dashboard.or(setup).or(verify)).toBeVisible()
  if (await dashboard.isVisible()) return                       // Viewer: no second step

  if (await setup.isVisible()) {
    const shown = (await setup.locator('code').textContent()) ?? ''
    keys.set(email, shown.replace(/\s/g, '').toUpperCase())
  }
  const key = keys.get(email)
  if (!key) throw new Error(`${email} already has two-step sign-in and this run doesn't know its key. Use a fresh database (Day 17, Step 4).`)

  await page.getByLabel('Code').fill(totp(key))
  await page.getByRole('button', { name: 'Verify' }).click()
  const saved = page.getByRole('button', { name: "I've saved them" })
  await expect(dashboard.or(saved)).toBeVisible()
  if (await saved.isVisible()) await saved.click()             // the first sign-in shows recovery codes once
  await expect(dashboard).toBeVisible()
}

/** Opens a page from the side menu, as a person would (no full page reload). */
export async function openPage(page: Page, menu: string, heading = menu) {
  await page.locator('aside').getByRole('link', { name: menu, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: heading })).toBeVisible()
}
