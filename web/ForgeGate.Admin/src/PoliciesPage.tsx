import { useCallback, useEffect, useState } from 'react'
import { apiFetch, apiJson } from './api/client'
import type { TenantPolicy, TenantPolicyList } from './types'

type Props = {
  tenantId: string
  enabled: boolean
  onSelectTenant?: (id: string) => void
}

export function PoliciesPage({ tenantId, enabled, onSelectTenant }: Props) {
  const [list, setList] = useState<TenantPolicy[]>([])
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  const [models, setModels] = useState('')
  const [concurrent, setConcurrent] = useState('')
  const [rpm, setRpm] = useState('')

  const load = useCallback(async () => {
    if (!enabled) return
    setLoading(true)
    setError('')
    try {
      const res = await apiJson<TenantPolicyList>('/admin/v1/tenant-policies')
      setList(res.data)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Load failed')
    } finally {
      setLoading(false)
    }
  }, [enabled])

  const loadTenant = useCallback(async () => {
    if (!enabled || !tenantId.trim()) return
    try {
      const p = await apiJson<TenantPolicy>(
        `/admin/v1/tenants/${encodeURIComponent(tenantId.trim())}/policy`,
      )
      setModels(p.allowed_models?.join(', ') ?? '')
      setConcurrent(p.max_concurrent_requests?.toString() ?? '')
      setRpm(p.requests_per_minute?.toString() ?? '')
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Load tenant failed')
    }
  }, [enabled, tenantId])

  useEffect(() => {
    void load()
  }, [load])

  useEffect(() => {
    void loadTenant()
  }, [loadTenant])

  const save = async () => {
    setError('')
    const allowed = models.trim()
      ? models.split(',').map((m) => m.trim()).filter(Boolean)
      : null
    const body = {
      allowed_models: allowed,
      max_concurrent_requests: concurrent.trim() ? Number(concurrent) : null,
      requests_per_minute: rpm.trim() ? Number(rpm) : null,
    }
    try {
      await apiJson(`/admin/v1/tenants/${encodeURIComponent(tenantId.trim())}/policy`, {
        method: 'PUT',
        body: JSON.stringify(body),
      })
      await load()
      await loadTenant()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Save failed')
    }
  }

  const remove = async (id: string) => {
    if (!confirm(`Remove stored policy for "${id}" and fall back to appsettings?`)) return
    try {
      await apiFetch(`/admin/v1/tenants/${encodeURIComponent(id)}/policy`, { method: 'DELETE' })
      await load()
      if (id === tenantId.trim()) await loadTenant()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Delete failed')
    }
  }

  return (
    <section className="panel">
      <h2>Tenant policies</h2>
      {error && <p className="err">{error}</p>}
      {loading && <p className="muted">Loading…</p>}

      <div className="editor">
        <h3>Edit: {tenantId || '—'}</h3>
        <p className="muted">Comma-separated model ids; empty allowlist = no model restriction.</p>
        <label>
          Allowed models
          <input value={models} onChange={(e) => setModels(e.target.value)} />
        </label>
        <label>
          Max concurrent
          <input type="number" min={0} value={concurrent} onChange={(e) => setConcurrent(e.target.value)} />
        </label>
        <label>
          Requests / minute
          <input type="number" min={0} value={rpm} onChange={(e) => setRpm(e.target.value)} />
        </label>
        <button type="button" className="primary" disabled={!enabled} onClick={() => void save()}>
          Save policy
        </button>
      </div>

      <table>
        <thead>
          <tr>
            <th>Tenant</th>
            <th>Source</th>
            <th>Models</th>
            <th>Concurrency</th>
            <th>RPM</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {list.map((p) => (
            <tr key={p.tenant_id}>
              <td>
                <button
                  type="button"
                  className="link"
                  onClick={() => {
                    onSelectTenant?.(p.tenant_id)
                    setModels(p.allowed_models?.join(', ') ?? '')
                    setConcurrent(p.max_concurrent_requests?.toString() ?? '')
                    setRpm(p.requests_per_minute?.toString() ?? '')
                  }}
                >
                  {p.tenant_id}
                </button>
              </td>
              <td>{p.stored ? 'database' : 'config'}</td>
              <td>{p.allowed_models?.length ? p.allowed_models.join(', ') : '—'}</td>
              <td>{p.max_concurrent_requests ?? '—'}</td>
              <td>{p.requests_per_minute ?? '—'}</td>
              <td>
                {p.stored && (
                  <button type="button" className="danger" onClick={() => void remove(p.tenant_id)}>
                    Revert
                  </button>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  )
}