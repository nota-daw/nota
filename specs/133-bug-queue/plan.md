# Implementation plan
[Spec](spec.md) · Refs #1298

## Approach
A serialized scheduled Action on develop runs a Python 3 script using gh.
Read open issues and PRs, reconcile progress labels, then recheck each selected
issue before reserving and assigning. Use only trusted checkout code. Never
execute issue content. Run offline tests before dispatch.

## Constitution check
CI only. Standard library and runner tools. No audio thread, ABI, managed,
localization or engine impact. Validate the workflow, preview and run the build.
