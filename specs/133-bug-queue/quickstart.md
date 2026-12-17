# Operating the bug queue

Run from the root with Python 3.10+ and an authenticated GitHub CLI.

```sh
python3 -m unittest discover -s scripts -p test_bug_queue.py
python3 scripts/bug_queue.py
```

In Actions, run **Bug queue** on develop with Preview checked. Check the
candidate numbers and free slots. The schedule runs at minutes 13 and 43.
Without a secret it only previews.

Enable Copilot cloud agent for Nota and for the assigning user. Follow
[GitHub's assignment instructions](https://docs.github.com/en/copilot/how-tos/use-copilot-agents/cloud-agent/use-cloud-agent-via-the-api)
to create a repository-scoped fine-grained user token with Actions, Contents,
Issues and Pull requests read/write. Store it as the Actions secret
`COPILOT_ASSIGN_TOKEN`. Adding it enables live scheduled runs. Disable the
workflow to pause. Removing the secret returns it to preview. Never paste
credentials into an issue. Do not run live mode locally.

On the first live run verify up to two assignments, the Actions bot's
reservation comment on #1298 and the draft PR targets. Keep that comment
intact across runs, including after closing #1298. A failed assignment
consumes one of ten daily slots. Days roll over at midnight in Moscow.

Use `agent-skip` to opt out. A linked open PR moves an investigation from
`agent-in-progress` to `agent-pr-open` on the next scan. Investigations with
no linked PR after six hours and PRs closed without resolving the bug get
`agent-blocked`. Review these manually. Apply `agent-needs-info` or
`agent-cannot-reproduce` as appropriate. To retry, confirm work has stopped,
remove the assignee and queue labels after the reservation expires. The
queue keeps recent reservations for at least 24 hours. Never auto-merge.
