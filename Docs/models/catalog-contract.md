# Model Catalog Domain Contract

## Status
OWNER-CONFIRMED semantics formalized. Implementation deferred. NO persistence changes.

## Purpose
Formalize canonical domain semantics for Model Catalog: LogicalModel, ProviderModel, matching, lifecycle, identity boundaries. This contract exists to prevent semantics drift in next persistence slice.

## 1. Concepts

### Provider
- Existing domain entity.
- Identity: `ProviderId` (ForgeGate internal), `Name` display.
- No persistence changes in this slice.

### LogicalModel
LogicalModel represents a concrete model/version/variant.
- Is NOT a model family.
- Has persistent internal `LogicalModelId` (ForgeGate internal identity).
- Has stable machine key for client/frontend addressing.
- Has canonical/display naming concept.
- Client/frontend addresses it by machine key, NOT DB ID.
- One LogicalModel can have multiple ProviderModels.
- Same canonical model identity must not result in duplicate LogicalModels.
- Mapping from ProviderModel can be changed later by Admin.

**Identity details**
- `LogicalModelId`: ForgeGate internal identity.
- MachineKey: client-facing identifier. FORMAT DEFERRED.
- CanonicalName: canonical naming. SEMANTICS DEFERRED for display name.
- DisplayName: display metadata. SEMANTICS DEFERRED.

**Constraints**
- Uniqueness by CanonicalName semantics DEFERRED.
- MachineKey format DEFERRED.
- DisplayName semantics DEFERRED.

### ProviderModel
ProviderModel is a distinct catalog concept representing one provider's concrete offering/native representation of a model.

Identity:
```
Provider + ProviderNativeModelId
```
ProviderModel:
- Belongs to exactly one Provider.
- Has provider-owned `ProviderNativeModelId`.
- Can be linked to one LogicalModel.
- May temporarily have no LogicalModel (`UNMAPPED`).
- Mapping can change later by Admin.
- Must not assign a LogicalModel ID autonomously.
- Is created/updated by discovery.
- Repeated discovery must update existing ProviderModel rather than create duplicates.
- Must survive provider disappearance.
- Lifecycle/availability changes belong to ProviderModel.
- Provider-specific factual metadata belongs to ProviderModel.

Conceptual metadata includes:
- Pricing/free offering.
- Capabilities.
- Context limits.
- Provider metadata.
- Availability/lifecycle.
- Provider-specific constraints.

Exact exhaustive field list DEFERRED.

### ModelRoute
Existing runtime contract linking Provider, LogicalModel, ProviderNativeModelId.
- Persists current routing configuration.
- ProviderModel persistence is distinct from ModelRoute persistence.
- ModelRoute persistence NOT in scope.

## 2. Matching / Mapping

### Exact match
Canonical model identity matching is case-insensitive exact matching.
Extra words are NOT exact match.
Example:
- `MiniMax M2.7` != `MiniMax M2.7 API`

### Candidate mapping
If exact match is not established but model may correspond:
- ProviderModel = UNMAPPED
- Candidate mapping proposed for Admin review.

No fuzzy matching implemented.
No automatic merge.

Admin may:
- Confirm mapping.
- Reject mapping.
- Map to another LogicalModel.
- Create/use a separate LogicalModel.
- Leave ProviderModel UNMAPPED.

### Metadata mismatch
If ProviderModels linked to same LogicalModel differ in factual capabilities/limits/etc:
- Keep mapping.
- Surface mismatch/alert.
- Do not silently unlink.

## 3. Catalog lifecycle

- Discovery can create ProviderModel.
- Discovery can update ProviderModel.
- Unchanged discovery is idempotent.
- Disappearance from provider discovery does NOT delete ProviderModel.
- Lifecycle/availability state changes are retained.
- History is required conceptually; exact history schema/mechanism DEFERRED.

## 4. Free / Pricing

- Free/Paid is a ProviderModel/offering property.
- LogicalModel itself is neither Free nor Paid.
- `MiniMax Free` means selection/filtering of a LogicalModel's free ProviderModel offering.
- If Free request has no eligible Free ProviderModel, routing must return explicit error.
- Must NOT silently fall back to paid ProviderModel.
Routing implementation NOT in scope.

## 5. Identity Model

| Identity | Type | Scope |
|----------|------|-------|
| ProviderId | ForgeGate internal identity | Internal |
| LogicalModelId | ForgeGate internal identity | Internal |
| ProviderModelId | ForgeGate internal identity | Internal |
| ProviderNativeModelId | Provider-owned identity | Provider-owned |
| MachineKey | Client-facing identifier | Client-facing |
| CanonicalName | Display metadata | Display |
| DisplayName | Display metadata | Display |

Do NOT invent concrete DB types or generation strategy beyond existing code.

## 6. Deferred

Explicitly deferred, not solved:
- Exact MachineKey format.
- Exact DisplayName semantics.
- Complete ProviderModel metadata schema.
- History table/event schema.
- Discovery scheduling.
- Freshness/TTL.
- Provider quota implementation.
- Benchmark.
- Fuzzy matching algorithm.
- Admin UI/workflow implementation.
- ModelRoute persistence.
- Routing migration.
- Provider-specific free inference algorithm.

## 7. References

- Docs/models/three-level.md
- Docs/models/addressing.md
- Docs/planning/dynamic-model-discovery-contract.md
- Docs/decisions/backlog.md

## 8. Change Log

2026-09-24: Initial domain contract formalization. No code changes.
