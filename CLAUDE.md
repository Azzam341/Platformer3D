# Platformer3D — Working Agreement

Unity 3D platformer project. Main session acts as the orchestrator. Work is routed through four project agents defined in `.claude/agents/`.

## Pipeline

| Layer | Agent | Model | Effort | Job |
|---|---|---|---|---|
| Lead | `project-lead` | Opus 5.5 | max | Plan, sequence, delegate, verify, report |
| Ideation | `ideation-visualizer` | Sonnet 5.5 | medium | Turn requests into diagrams and specs |
| Engineering | `unity-engineer` | Sonnet 5.5 | high | Scripts, scene/prefab setup, animation wiring, making the game run |
| Implementation | `worker` | Haiku 5.5 | low | Execute single, fully specified edits |

Flow: **request → project-lead → ideation-visualizer (visual spec) → unity-engineer (build and wire) → worker (mechanical edits) → project-lead review → user report.**

## Rules for the orchestrator

- Route visual, layout, flow, and architecture work through the ideation agent before engineering.
- Route all Unity setup and wiring through `unity-engineer`, not `worker`.
- Send `worker` only tasks with an exact file, exact change, and exact acceptance check.
- Run independent agents in parallel; serialize anything touching the same file.
- Verify agent claims by static inspection (code, prefab/scene YAML, batch-mode logs). Never use Unity MCP, Play Mode, the Test Runner or simulated input: the user tests everything. Unity batch mode is allowed for asset processing only, with the Editor closed.
- Blender MCP is allowed for Blender-only work (inspect `.blend`, export FBX).
- Log every meaningful change: `Documentation/*.docx` (append-only, backup first, via `Documentation/tools/append_docx_entry.py`), `development_activity.jsonl`, `TASK_REGISTRY.md`.
- Ask the user only for decisions that depend on them. Otherwise decide and list the decision.

## Project conventions

- No editor test runs (the user tests). If any batch-mode run changes `PlayerSettings.runInBackground`, restore it to 0.
- Enemy walker FBX: needs `globalScale 0.008` and vertex-colour material; only the Walk take is used. See memory.
- Do not commit unless explicitly asked.
