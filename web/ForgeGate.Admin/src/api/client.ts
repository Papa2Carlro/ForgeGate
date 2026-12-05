const STORAGE_BASE = 'forgegate.apiBase'
const STORAGE_KEY = 'forgegate.adminKey'

export function getApiBase(): string {
  return localStorage.getItem(STORAGE_BASE)?.replace(/\/$/, '') ?? ''
}

export function setApiBase(base: string) {
  localStorage.setItem(STORAGE_BASE, base.replace(/\/$/, ''))
}

export function getAdminKey(): string {
  return localStorage.getItem(STORAGE_KEY) ?? ''
}

export function setAdminKey(key: string) {
  localStorage.setItem(STORAGE_KEY, key)
}

export class ApiError extends Error {
  status: number
  code?: string

  constructor(status: number, message: string, code?: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
  }
}

async function parseError(res: Response): Promise<ApiError> {
  let message = res.statusText
  let code: string | undefined
  try {
    const body = (await res.json()) as { error?: { message?: string; code?: string } }
    message = body.error?.message ?? message
    code = body.error?.code
  } catch {
    /* non-json */
  }
  return new ApiError(res.status, message, code)
}

export async function apiFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const base = getApiBase()
  const url = `${base}${path.startsWith('/') ? path : `/${path}`}`
  const headers = new Headers(init.headers)
  const key = getAdminKey()
  if (key) headers.set('Authorization', `Bearer ${key}`)
  if (init.body && !headers.has('Content-Type'))
    headers.set('Content-Type', 'application/json')
  const res = await fetch(url, { ...init, headers })
  if (!res.ok) throw await parseError(res)
  return res
}

export async function apiJson<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await apiFetch(path, init)
  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}