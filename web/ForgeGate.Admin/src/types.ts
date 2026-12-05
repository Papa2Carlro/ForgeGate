export type TenantPolicy = {
  tenant_id: string
  stored: boolean
  allowed_models: string[] | null
  max_concurrent_requests: number | null
  requests_per_minute: number | null
}

export type TenantPolicyList = { data: TenantPolicy[] }

export type KeyMetadata = {
  id: string
  name: string
  isRevoked: boolean
  isExpired: boolean
  createdAt: string
  expiresAt: string | null
}

export type KeyList = { data: KeyMetadata[] }

export type CreateKeyResponse = {
  id: string
  name: string
  api_key: string
}