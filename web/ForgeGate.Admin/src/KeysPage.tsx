import { useCallback, useEffect, useState } from 'react'
import { apiFetch, apiJson } from './api/client'
import type { CreateKeyResponse, KeyList, KeyMetadata } from './types'

type Props = { tenantId: string; enabled: boolean }

export function KeysPage({ tenantId, enabled }: Props) {
  const [keys, setKeys] = useState<KeyMetadata[]>([])
  const [error, setError] = useState('')
  const [name, setName] = useState('ops-key')
  const [issued, setIssued] = useState<CreateKeyResponse | null>(null)

  const load = useCallback(async () => {
    if (!enabled || !tenantId.trim()) return
    setError('')
    try {
      const res = await apiJson<KeyList>(
        `/admin/v1/tenants/${encodeURIComponent(tenantId.trim())}/keys`,
      )
      setKeys(res.data)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Load failed')
    }
  }, [enabled, tenantId])

  useEffect(() => {
    void load()
  }, [load])

  const issue = async () => {
    setIssued(null)
    setError('')
    try {
      const res = await apiJson<CreateKeyResponse>(
        `/admin/v1/tenants/${encodeURIComponent(tenantId.trim())}/keys`,
        { method: 'POST', body: JSON.stringify({ name: name.trim() || 'ops-key' }) },
      )
      setIssued(res)
      await load()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Issue failed')
    }
  }

  const revoke = async (id: string) => {
    if (!confirm('Revoke this key? Clients using it will get 401.')) return
    try {
      await apiFetch(
        `/admin/v1/tenants/${encodeURIComponent(tenantId.trim())}/keys/${encodeURIComponent(id)}`,
        { method: 'DELETE' },
      )
      await load()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Revoke failed')
    }
  }

  return (
    <section className="panel">
      <h2>API keys</h2>
      {error && <p className="err">{error}</p>}
      <p className="muted">Tenant must be bootstrapped (Owner user exists). Plaintext keys are shown once on create.</p>

      <div className="field-row">
        <label>
          New key name
          <input value={name} onChange={(e) => setName(e.target.value)} minLength={3} />
        </label>
        <button type="button" className="primary" disabled={!enabled} onClick={() => void issue()}>
          Issue key
        </button>
      </div>

      {issued && (
        <div className="banner ok">
          <strong>Copy now — shown once:</strong>
          <code>{issued.api_key}</code>
          <span>
            ({issued.name}, id {issued.id})
          </span>
        </div>
      )}

      <table>
        <thead>
          <tr>
            <th>Name</th>
            <th>Id</th>
            <th>Created</th>
            <th>Status</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {keys.map((k) => (
            <tr key={k.id}>
              <td>{k.name}</td>
              <td className="mono">{k.id}</td>
              <td>{new Date(k.createdAt).toLocaleString()}</td>
              <td>
                {k.isRevoked ? 'revoked' : k.isExpired ? 'expired' : 'active'}
              </td>
              <td>
                {!k.isRevoked && (
                  <button type="button" className="danger" onClick={() => void revoke(k.id)}>
                    Revoke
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