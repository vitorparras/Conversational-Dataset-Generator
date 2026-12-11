"""Tells if a commit of the main holds a tree a green pull request run already tested.

Each pull request run records the tree of the merge ref it checked out, in an artifact named after
that tree. The push is skipped only for a tree such a green run of this repository recorded, on the
head of the pull request the commit closed, with every check the ruleset requires green on that
head. Nothing is deduced from the head or the base. Any doubt or error: the whole ruler runs.
"""

from __future__ import annotations

import json
from typing import Any, cast

from ci.shared.common import Context

WORKFLOW = "verify-code.yml"
TREE_ARTIFACT = "arvore-{tree}"
GREEN = ("success", "skipped")
Json = dict[str, Any]


def _api(ctx: Context, path: str) -> Any:
    outcome = ctx.run(["gh", "api", path], ctx.root)
    return json.loads(outcome.text) if outcome.ok else None


def _object(ctx: Context, path: str) -> Json:
    return cast("Json", _api(ctx, path) or {})


def _required(ctx: Context, repository: str) -> set[str]:
    rules = cast("list[Json]", _api(ctx, f"repos/{repository}/rules/branches/main") or [])
    return {
        str(c["context"])
        for rule in rules
        if rule["type"] == "required_status_checks"
        for c in cast("list[Json]", rule["parameters"]["required_status_checks"])
    }


def _all_required_green(ctx: Context, repository: str, head: str, required: set[str]) -> bool:
    checks = _object(ctx, f"repos/{repository}/commits/{head}/check-runs?per_page=100")
    runs = cast("list[Json]", checks.get("check_runs", []))
    states = {str(c["name"]): c["conclusion"] for c in runs if c["name"] in required}
    return bool(required) and set(states) == required and all(v in GREEN for v in states.values())


def _closed_head(ctx: Context, repository: str, sha: str) -> str | None:
    pulls = cast("list[Json]", _api(ctx, f"repos/{repository}/commits/{sha}/pulls") or [])
    heads = [str(p["head"]["sha"]) for p in pulls if p.get("merge_commit_sha") == sha]
    return heads[0] if len(heads) == 1 else None


def _recorded_by(ctx: Context, repository: str, tree: str, head: str) -> list[Json]:
    name = TREE_ARTIFACT.format(tree=tree)
    found = _object(ctx, f"repos/{repository}/actions/artifacts?name={name}&per_page=100")
    runs: list[Json] = []
    for artifact in cast("list[Json]", found.get("artifacts", [])):
        run = _object(ctx, f"repos/{repository}/actions/runs/{artifact['workflow_run']['id']}")
        own = cast("Json", run.get("head_repository") or {}).get("full_name") == repository
        done = run.get("event") == "pull_request" and run.get("conclusion") == "success"
        kept = not artifact["expired"] and WORKFLOW in str(run.get("path"))
        if own and done and kept and run.get("head_sha") == head:
            runs.append(run)
    return runs


def tested(ctx: Context, repository: str, sha: str) -> bool:
    outcome = ctx.run(["git", "rev-parse", f"{sha}^{{tree}}"], ctx.root)
    required, closed = _required(ctx, repository), _closed_head(ctx, repository, sha)
    if not outcome.ok or closed is None:
        return False
    return any(
        _all_required_green(ctx, repository, str(run["head_sha"]), required)
        for run in _recorded_by(ctx, repository, outcome.text.strip(), closed)
    )
