export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

type Query = Record<string, string | number | boolean | null | undefined>

const qs = (q?: Query) => {
  if (!q) return ''
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(q)) if (v !== undefined && v !== null && v !== '') p.set(k, String(v))
  const s = p.toString()
  return s ? `?${s}` : ''
}

async function req<T>(method: string, path: string, opts: { q?: Query; body?: unknown; form?: FormData } = {}) {
  const res = await fetch(`/api${path}${qs(opts.q)}`, {
    method,
    credentials: 'include',
    headers: opts.body !== undefined ? { 'Content-Type': 'application/json' } : undefined,
    body: opts.form ?? (opts.body !== undefined ? JSON.stringify(opts.body) : undefined),
  })
  if (res.status === 401 && !path.startsWith('/auth/login')) window.dispatchEvent(new Event('painel:nao-autenticado'))
  if (!res.ok) {
    let msg = `Erro ${res.status}`
    try {
      const j = await res.json()
      msg = j.erro ?? j.detail ?? j.title ?? msg
    } catch {
      /* corpo vazio */
    }
    throw new ApiError(res.status, msg)
  }
  const tipo = res.headers.get('content-type') ?? ''
  return (tipo.includes('json') ? await res.json() : undefined) as T
}

export const api = {
  get: <T>(path: string, q?: Query) => req<T>('GET', path, { q }),
  post: <T>(path: string, body?: unknown, q?: Query) => req<T>('POST', path, { body: body ?? {}, q }),
  put: <T>(path: string, body: unknown) => req<T>('PUT', path, { body }),
  del: <T>(path: string) => req<T>('DELETE', path),
  upload: <T>(path: string, form: FormData, q?: Query) => req<T>('POST', path, { form, q }),
}

export const urlApi = (path: string, q?: Query) => `/api${path}${qs(q)}`
