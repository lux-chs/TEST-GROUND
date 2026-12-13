# Workspace Rules

## Git Commit & Push Checkpoints
- After completing edits in this repository, check the uncommitted file count (`git status --porcelain -uall`).
- Whenever there are **50 or more uncommitted changes**, explicitly ask the user whether they would like to commit and push the changes to the default `main` branch (`origin main`).
- Always wait for the user's confirmation before running `git commit` or `git push`.
