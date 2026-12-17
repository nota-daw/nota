# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

import unittest
from datetime import datetime, timedelta
from unittest.mock import patch

import bug_queue as q


def issue(n, *tags):
    return dict(number=n, state="OPEN", createdAt=f"2026-12-{n:02d}",
                labels=[{"name": t} for t in ("bug", *tags)],
                assignees=[], closedByPullRequestsReferences=[])


class QueueTests(unittest.TestCase):
    def test_order_and_exclusions(self):
        reports = [issue(1), issue(2, "approved"), issue(3, "critical"), issue(4),
                   issue(5, "agent-skip"), issue(6, q.ACTIVE), issue(7, q.BLOCKED),
                   issue(8), issue(9)]
        reports[-1]["assignees"] = [{}]
        reports[-2]["closedByPullRequestsReferences"] = [{}]
        self.assertEqual([3, 2, 1, 4], [i["number"] for i in
                         sorted(filter(q.eligible, reports), key=q.priority)])

    def test_capacity(self):
        now = datetime(2026, 12, 16, 23, 59, tzinfo=q.MSK)
        entries = {str(n): now.isoformat() for n in range(9)}
        self.assertEqual(q.capacity(entries, now, 0, 0), 1)
        entries["10"] = now.isoformat()
        self.assertEqual(q.capacity(entries, now, 0, 0), 0)
        self.assertEqual(q.capacity(entries, now + timedelta(minutes=1), 0, 0), 2)
        for active, prs, expected in [(0, 5, 0), (1, 4, 0), (0, 4, 1), (2, 0, 0)]:
            self.assertEqual(q.capacity({}, now, active, prs), expected)

    @patch("bug_queue.transition")
    def test_reconcile(self, update):
        now = datetime.now(q.MSK)
        entries = {"1": now.isoformat(), "2": (now - timedelta(hours=7)).isoformat()}
        reports = [issue(1), issue(2), issue(3, q.ACTIVE), issue(4, q.REVIEW)]
        reports[2]["closedByPullRequestsReferences"] = [{}]
        self.assertEqual(q.reconcile(reports, entries, now, True), 1)
        self.assertEqual([c.args[1] for c in update.call_args_list],
                         [q.ACTIVE, q.BLOCKED, q.REVIEW, q.BLOCKED])

    @patch("bug_queue.gh")
    def test_preview_only_reads(self, api):
        api.side_effect = [[], [issue(1)], []]
        q.run()
        self.assertEqual(api.call_count, 3)
        for call in api.call_args_list:
            self.assertFalse(call.kwargs)
            self.assertNotIn("-X", call.args)

    @patch("bug_queue.check_agent")
    @patch("bug_queue.gh")
    def test_recheck_and_reserve_before_failure(self, api, check):
        claimed = issue(1)
        claimed["assignees"] = [{}]
        api.side_effect = [[], [issue(1), issue(2), issue(3)],
                           [dict(author=None, body="Refs #2", headRefName="fix")],
                           claimed, issue(3), {"id": 42}, [], TimeoutError()]
        with self.assertRaises(TimeoutError):
            q.run(True)
        calls = api.call_args_list
        self.assertIn('"3"', calls[5].kwargs["data"]["body"])
        self.assertEqual(calls[6].kwargs["data"]["labels"], [q.ACTIVE])
        self.assertTrue(calls[7].kwargs["user"])
        self.assertIn("/3/assignees", calls[7].args[1])

    @patch("bug_queue.check_agent")
    @patch("bug_queue.gh")
    def test_tenth_slot_and_replay(self, api, check):
        entries = {str(n): datetime.now(q.MSK).isoformat() for n in range(1, 10)}
        record = {"id": 42, "user": {"login": "github-actions[bot]"},
                  "body": q.MARKER + q.json.dumps(entries)}
        reports = [issue(10), issue(11)]
        api.side_effect = [[[record]], reports, [], issue(10), {"id": 42}, [],
                           {"assignees": [{"login": q.BOT + "[bot]"}]}]
        q.run(True)
        self.assertEqual(api.call_count, 7)
        self.assertEqual(api.call_args_list[4].args[-1], "PATCH")
        record["body"] = api.call_args_list[4].kwargs["data"]["body"]
        api.side_effect = [[[record]], [issue(11)], []]
        q.run(True)
        self.assertEqual(api.call_count, 10)
