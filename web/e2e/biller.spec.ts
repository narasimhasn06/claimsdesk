import { test, expect, type Page } from '@playwright/test'
import { BASE_URL, openPage, signIn } from './helpers'

test.describe.configure({ mode: 'serial' })

let page: Page
test.beforeAll(async ({ browser }) => {
  page = await browser.newPage({ baseURL: BASE_URL })
  await signIn(page, 'biller@summitbilling.test')
})
test.afterAll(async () => { await page.close() })

test('moves a Submitted claim to In review', async () => {
  await openPage(page, 'Claims')
  await page.getByRole('group', { name: 'Filter by status' }).getByRole('button', { name: 'Submitted' }).click()
  const firstRow = page.getByRole('table').locator('tbody tr').first()
  await expect(firstRow).toContainText('Submitted')            // wait until the filtered list has loaded
  await firstRow.getByRole('link').click()
  await expect(page.getByRole('heading', { level: 1, name: /^CLM-/ })).toBeVisible()

  await page.getByLabel(/New status/).selectOption({ label: 'In review' })
  await page.getByLabel('Note (optional)').fill('Moved by the end-to-end test')
  await page.getByRole('button', { name: 'Save status' }).click()
  await expect(page.getByText('New status (now: In review)')).toBeVisible()
})

test('upload refuses a file that only pretends to be a PDF', async () => {
  await openPage(page, 'Review', 'Review queue')
  await page.locator('input[type="file"]').setInputFiles({
    name: 'not-really.pdf',
    mimeType: 'application/pdf',
    buffer: Buffer.from('plain text pretending to be a PDF'),
  })
  await expect(page.getByText('Only PDF, PNG and JPEG files are accepted.')).toBeVisible()
})

test('downloads the report as Excel and PDF', async () => {
  await openPage(page, 'Reports')

  const excel = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download Excel' }).click()
  expect((await excel).suggestedFilename()).toMatch(/\.xlsx$/)

  const pdf = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download PDF' }).click()
  expect((await pdf).suggestedFilename()).toMatch(/\.pdf$/)
})
