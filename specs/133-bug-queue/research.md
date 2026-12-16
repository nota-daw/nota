# Decisions
GitHub [automations](https://docs.github.com/en/copilot/how-tos/use-copilot-agents/cloud-agent/create-automations)
exclude public repositories. Use the [assignment API](https://docs.github.com/en/copilot/how-tos/use-copilot-agents/cloud-agent/use-cloud-agent-via-the-api)
with a dedicated user token. Reserve before sending to prevent ambiguous
responses from causing duplicate work. Counting completed PRs alone would
allow unlimited attempts.
