import { expect, test, type Page } from '@playwright/test'

const apiUrl = 'http://localhost:5178'

async function signIn(page: Page) {
  const response = await page.request.post(`${apiUrl}/dev/auth/login`, {
    data: { familyName: `E2E ${crypto.randomUUID()}`, memberDisplayName: 'Alice', preferredLanguage: 0 },
  })
  expect(response.ok()).toBe(true)
}

test('every signed-in page renders with real API data', async ({ page }) => {
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  await signIn(page)

  for (const [path, title] of [
    ['/app/home', 'Today’s shelf'],
    ['/app/scans', 'Scans'],
    ['/app/library', 'Library'],
    ['/app/settings', 'Settings'],
  ]) {
    await page.goto(path)
    await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible()
    await page.waitForLoadState('networkidle')
    expect(errors, `errors on ${path}`).toEqual([])
  }
})

test('an admin can scan for a member and manage the family', async ({ page }) => {
  await signIn(page)

  await page.goto('/app/scans')
  await expect(page.getByLabel('Scan for member')).toContainText('Alice')

  await page.goto('/app/settings')
  await expect(page.getByText('Admin · Placeholder · Active')).toBeVisible()
  await page.getByLabel('Add a placeholder member').fill('Mia')
  await page.getByRole('button', { name: 'Add member' }).click()
  await expect(page.getByText('Member · Placeholder · Active')).toBeVisible()

  await page.getByLabel('Invitee email').fill('bob@example.com')
  await page.getByRole('button', { name: 'Send invitation' }).click()
  await expect(page.getByText(/^Pending · Expires/)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Revoke' })).toBeVisible()
})

test('a member can switch to Chinese and find it again on another device', async ({ page, browser }) => {
  const member = { familyName: `E2E ${crypto.randomUUID()}`, memberDisplayName: 'Mei' }
  await page.request.post(`${apiUrl}/dev/auth/login`, { data: { ...member, preferredLanguage: 0 } })
  await page.goto('/app/settings')
  await page.getByRole('combobox', { name: 'Language', exact: true }).selectOption('中文')
  await expect(page.getByRole('combobox', { name: '语言', exact: true })).toBeEnabled()

  for (const [path, title] of [
    ['/app/home', '今日书架'],
    ['/app/scans', '扫描'],
    ['/app/library', '藏书'],
    ['/app/settings', '设置'],
  ]) {
    await page.goto(path)
    await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible()
  }

  const otherDevice = await browser.newContext()
  await otherDevice.request.post(`${apiUrl}/dev/auth/login`, { data: { ...member, preferredLanguage: 0 } })
  const otherPage = await otherDevice.newPage()
  await otherPage.goto('/app/home')
  await expect(otherPage.getByRole('heading', { level: 1, name: '今日书架' })).toBeVisible()
  await otherDevice.close()
})
