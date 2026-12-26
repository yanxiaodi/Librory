export type SignInProvider = 0 | 1

export type SignInMethod = {
  provider: SignInProvider
  email: string | null
}

export async function listSignInMethods(): Promise<SignInMethod[]> {
  const response = await fetch('/api/account/sign-in-methods', { credentials: 'include' })
  if (!response.ok) throw new Error(`Sign-in methods could not be loaded (${response.status}).`)
  return await response.json() as SignInMethod[]
}
