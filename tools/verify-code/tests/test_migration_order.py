"""Tests for the migration_order step against a synthetic git repository."""

from __future__ import annotations

import tempfile
import unittest
from collections.abc import Sequence
from pathlib import Path

from steps import migration_order
from steps.common import CommandOutcome, run_process

from . import support

SQL = "core/src/Core.Persistence/Migrations/Sql"
EDITED = "migração publicada não se altera; a mudança vai numa migração nova"


class MigrationOrderTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.repo = support.git_repository(Path(self._tmp.name))

    def publish_on_main(self, *names: str) -> None:
        """Commits the migrations on `main` after the branch forked, as a merged pull request."""
        support.git(self.repo, "checkout", "-q", "main")
        support.commit_files(self.repo, [f"{SQL}/{name}" for name in names], 1)
        support.git(self.repo, "checkout", "-q", "change")

    def publish_and_bring(self, name: str) -> None:
        """Publishes the migration on `main` and brings `main` into the branch."""
        self.publish_on_main(name)
        support.git(self.repo, "merge", "-q", "main")

    def commit_on_branch(self, *args: str) -> None:
        support.git(self.repo, *args)
        support.git(self.repo, "commit", "-q", "-am", "change")

    def add_on_branch(self, *names: str) -> None:
        support.commit_files(self.repo, [f"{SQL}/{name}" for name in names], 1)

    def step(self) -> migration_order.StepResult:
        return migration_order.run(support.context(self.repo, base="main"))

    def test_a_migration_dated_before_the_last_one_of_the_base_fails(self) -> None:
        self.publish_on_main("202611171000-a.sql")
        self.add_on_branch("202611161500-b.sql")

        result = self.step()

        self.assertFalse(result.ok)
        self.assertIn("202611161500-b.sql: ordena antes de 202611171000-a.sql", result.details[0])

    def test_a_migration_dated_after_every_one_of_the_base_passes(self) -> None:
        self.publish_on_main("0059-old.sql", "202611171000-a.sql")
        self.add_on_branch("202611181200-b.sql")

        result = self.step()

        self.assertTrue(result.ok, result.details)
        self.assertIn("1 migrações novas, todas depois das 2 da base", result.details[0])

    def test_a_new_numbered_migration_fails_because_the_name_is_the_moment(self) -> None:
        self.add_on_branch("0055-new.sql")

        result = self.step()

        self.assertFalse(result.ok)
        self.assertIn("leva o nome AAAAMMDDHHMM-nome.sql", result.details[0])

    def test_a_branch_without_new_migrations_passes(self) -> None:
        support.commit_files(self.repo, ["src/a.cs"], 1)

        result = self.step()

        self.assertTrue(result.ok, result.details)

    def test_editing_a_published_migration_fails(self) -> None:
        self.publish_and_bring("202611171000-a.sql")
        support.commit_files(self.repo, [f"{SQL}/202611171000-a.sql"], 2)

        result = self.step()

        self.assertFalse(result.ok)
        self.assertEqual(result.details, (f"202611171000-a.sql: {EDITED}",))

    def test_deleting_a_published_migration_fails(self) -> None:
        self.publish_and_bring("0059-old.sql")
        self.commit_on_branch("rm", "-q", f"{SQL}/0059-old.sql")

        result = self.step()

        self.assertFalse(result.ok)
        self.assertEqual(result.details, (f"0059-old.sql: {EDITED}",))

    def test_renaming_a_published_migration_fails_on_the_old_name(self) -> None:
        self.publish_and_bring("202611171000-a.sql")
        old, new = f"{SQL}/202611171000-a.sql", f"{SQL}/202611181200-a.sql"
        self.commit_on_branch("mv", old, new)

        result = self.step()

        self.assertFalse(result.ok)
        self.assertEqual(result.details, (f"202611171000-a.sql: {EDITED}",))

    def test_editing_a_migration_the_branch_added_passes(self) -> None:
        self.publish_on_main("202611171000-a.sql")
        self.add_on_branch("202611181200-b.sql")
        support.commit_files(self.repo, [f"{SQL}/202611181200-b.sql"], 2)

        result = self.step()

        self.assertTrue(result.ok, result.details)

    def test_editing_a_published_sql_outside_the_migrations_passes(self) -> None:
        support.git(self.repo, "checkout", "-q", "main")
        support.commit_files(self.repo, ["tools/database/seed.sql"], 1)
        support.git(self.repo, "checkout", "-q", "change")
        support.git(self.repo, "merge", "-q", "main")
        support.commit_files(self.repo, ["tools/database/seed.sql"], 2)

        result = self.step()

        self.assertTrue(result.ok, result.details)

    def test_a_failed_read_of_the_changed_migrations_fails(self) -> None:
        def git_failing_on_changes(command: Sequence[str], cwd: Path) -> CommandOutcome:
            if "--no-renames" in command:
                return CommandOutcome(False, "fatal: bad revision")
            return run_process(command, cwd)

        result = migration_order.run(support.context(self.repo, git_failing_on_changes, "main"))

        self.assertFalse(result.ok)
        self.assertEqual(result.details[0], "a leitura das migrações contra a base falhou")

    def test_without_a_base_the_step_fails(self) -> None:
        result = migration_order.run(support.context(self.repo))

        self.assertFalse(result.ok)
        self.assertIn("--base", result.details[0])
