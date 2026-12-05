import { useState } from 'react'
import './App.css'
import { ConnectionBar, getDefaultTenant } from './ConnectionBar'
import { KeysPage } from './KeysPage'
import { PoliciesPage } from './PoliciesPage'

type Tab = 'policies' | 'keys'

function App() {
  const [tab, setTab] = useState<Tab>('policies')
  const [tenantId, setTenantId] = useState(getDefaultTenant)
  const [connected, setConnected] = useState(false)

  return (
    <div className="app">
      <header>
        <h1>ForgeGate Admin</h1>
        <p className="muted">Operator console — policies &amp; API keys</p>
      </header>

      <ConnectionBar tenantId={tenantId} onTenantId={setTenantId} onConnectionOk={setConnected} />

      <nav className="tabs">
        <button type="button" className={tab === 'policies' ? 'active' : ''} onClick={() => setTab('policies')}>
          Policies
        </button>
        <button type="button" className={tab === 'keys' ? 'active' : ''} onClick={() => setTab('keys')}>
          Keys
        </button>
      </nav>

      {!connected && (
        <p className="muted">Save connection settings and click <strong>Test</strong> to load data.</p>
      )}

      {tab === 'policies' ? (
        <PoliciesPage tenantId={tenantId} enabled={connected} onSelectTenant={setTenantId} />
      ) : (
        <KeysPage tenantId={tenantId} enabled={connected} />
      )}
    </div>
  )
}

export default App