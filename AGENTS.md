# Working rules

- Read docs/PROJECT_SPEC.md, ROADMAP.md, STATUS.md, HANDOFF.md first; keep them accurate.
- Never delete or overwrite existing user files; never overwrite a VMF; preserve BSP/VMF inputs.
- Never do destructive operations in folders holding the user's Hammer snapshots.
- Ask before installing software, SDKs or system dependencies, or changing machine settings.
- Tests are mandatory. No new major feature while defects or untested foundations remain.
- Build and test: `dotnet test` with `%LOCALAPPDATA%\Microsoft\dotnet` on PATH.
- Shell commands get truncated when long; write large files with the file tool.
- Commit messages: all lowercase, short and plain. No Co-Authored-By or "Generated with" lines.
