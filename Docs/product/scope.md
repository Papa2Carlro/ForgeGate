# Product Scope

ForgeGate: public open-source hybrid system.

Current implementation: OpenAI-compatible gateway ONLY.
Future optional: Agent Guard / control plane.

Gateway can inspect candidate tool calls before forwarding to client (interception), but does NOT own the execution runtime. This is a limitation — it is not equivalent to owning actual execution.

Internal bounded correction/replan loop: implemented as an opt-in orchestration feature (budget via `AgentGuard:CorrectionBudget`, default 0 = disabled; see `Docs/decisions/correction-loop-framework.md`).
