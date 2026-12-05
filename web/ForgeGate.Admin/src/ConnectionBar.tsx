import { useState } from 'react'
import { apiFetch, getAdminKey, getApiBase, setAdminKey, setApiBase } from './api/client'

const TENANT_KEY = 'forgegate.tenantId'

export function getDefaultTenant(): string {
  return localStorage.getItem(TENANT_KEY) ?? 'default'
}

export function setDefaultTenant(tenant: string) {
  localStorage.setItem(TENANT_KEY, tenant.trim())
}

type Props = {
  tenantId: string
  onTenantId: (v: string) => void
  onConnectionOk: (ok: boolean) => void
}

export function ConnectionBar({ tenantId, onTenantId, onConnectionOk }: Props) {
  const [base, setBase] = useState(getApiBase)
  const [key, setKey] = useState(getAdminKey)
  const [status, setStatus] = useState<'idle' | 'ok' | 'fail'>('idle')
  const [detail, setDetail] = useState('')

  const save = () => {
    setApiBase(base)
    setAdminKey(key)
    setDefaultTenant(tenantId)
    setStatus('idle')
    setDetail('Saved locally.')
  }

  const test = async () => {
    setApiBase(base)
    setAdminKey(key)
    try {
      const health = await fetch(`${base.replace(/\/$/, '')}/health`)
      if (!health.ok) throw new Error(`health ${health.status}`)
      await apiFetch('/admin/v1/tenant-policies')
      setStatus('ok')
      setDetail('API + admin key OK')
      onConnectionOk(true)
    } catch (e) {
      setStatus('fail')
      setDetail(e instanceof Error ? e.message : 'Connection failed')
      onConnectionOk(false)
    }
  }

  return (
    <section className="panel connection">
      <h2>Connection</h2>
      <div className="field-row">
        <label>
          API base
          <input
            value={base}
            onChange={(e) => setBase(e.target.value)}
            placeholder="empty = same origin (Vite proxy)"
          />
        </label>
        <label>
          Admin bearer key
          <input
            type="password"
            value={key}
            onChange={(e) => setKey(e.target.value)}
            placeholder="plaintext admin secret"
            autoComplete="off"
          />
        </label>
        <label>
          Tenant id
          <input
            value={tenantId}
            onChange={(e) => onTenantId(e.target.value)}
            placeholder="default"
          />
        </label>
      </div>
      <div className="actions">
        <button type="button" onClick={save}>
          Save
        </button>
        <button type="button" className="primary" onClick={() => void test()}>
          Test
        </button>
        {detail && (
          <span className={status === 'fail' ? 'err' : status === 'ok' ? 'ok' : 'muted'}>
            {detail}
          </span>
        )}
      </div>
    </section>
  )
}