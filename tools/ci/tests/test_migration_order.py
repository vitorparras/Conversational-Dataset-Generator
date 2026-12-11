"""migration_order.sh against a synthetic git repository: the branch only adds migrations, named
by moment and sorted after every one the base has."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "migration_order.sh"
SQL = "core/src/Core.Persistence/Migrations/Sql"
EDITED = "migração publicada não se altera; a mudança vai numa migração nova"


@unittest.skipIf(support.BASH is None, "bash is needed to run the script as the runner does")
class MigrationOrderTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.repo = support.repository(Path(self._tmp.name))

    def publish_on_main(self, *names: str) -> None:
        """Commits the migrations on `main` after the branch forked, as a merged pull request."""
        support.git(self.repo, "checkout", "-q", "main")
        support.commit_files(self.repo, [f"{SQL}/{name}" for name in names], 1)
        support.git(self.repo, "checkout", "-q", "change")

    def publish_and_bring(self, name: str) -> None:
        """Publishes the migration on `main` and brings `main` into the branch."""
        self.publish_on_main(name)
        support.git(self.repo, "merge", "-q", "--no-edit", "main")

    def commit_on_branch(self, *args: str) -> None:
        support.git(self.repo, *args)
        support.git(self.repo, "commit", "-q", "-am", "change")

    def add_on_branch(self, *names: str) -> None:
        support.commit_files(self.repo, [f"{SQL}/{name}" for name in names], 1)

    def check(self, *args: str) -> tuple[int, list[str]]:
        return support.run(SCRIPT, self.repo, *(args or ("main",)))

    def test_a_migration_dated_before_the_last_one_of_the_base_fails(self) -> None:
        self.publish_on_main("202611171000-a.sql")
        self.add_on_branch("202611161500-b.sql")

        code, lines = self.check()

        self.assertEqual(code, 1)
        self.assertEqual(
            lines,
            [
                "202611161500-b.sql: ordena antes de 202611171000-a.sql, que a base já tem; "
                "traga o main e renomeie para depois"
            ],
        )

    def test_a_migration_dated_as_the_last_one_of_the_base_fails(self) -> None:
        self.publish_on_main("202611171000-a.sql")
        support.commit_files(self.repo, [f"{SQL}/202611171000-a.sql"], 2)

        self.assertEqual(self.check()[0], 1)

    def test_a_migration_dated_after_every_one_of_the_base_passes(self) -> None:
        self.publish_on_main("0059-old.sql", "202611171000-a.sql")
        self.add_on_branch("202611181200-b.sql")

        self.assertEqual(self.check(), (0, ["1 migrações novas, todas depois das 2 da base"]))

    def test_a_new_numbered_migration_fails_because_the_name_is_the_moment(self) -> None:
        self.add_on_branch("0055-new.sql")

        code, lines = self.check()

        self.assertEqual(code, 1)
        self.assertEqual(lines, ["0055-new.sql: a migração nova leva o nome AAAAMMDDHHMM-nome.sql"])

    def test_a_branch_without_new_migrations_passes(self) -> None:
        support.commit_files(self.repo, ["src/a.cs"], 1)

        self.assertEqual(self.check(), (0, ["0 migrações novas, todas depois das 0 da base"]))

    def test_editing_a_published_migration_fails(self) -> None:
        self.publish_and_bring("202611171000-a.sql")
        support.commit_files(self.repo, [f"{SQL}/202611171000-a.sql"], 2)

        self.assertEqual(self.check(), (1, [f"202611171000-a.sql: {EDITED}"]))

    def test_deleting_a_published_migration_fails(self) -> None:
        self.publish_and_bring("0059-old.sql")
        self.commit_on_branch("rm", "-q", f"{SQL}/0059-old.sql")

        self.assertEqual(self.check(), (1, [f"0059-old.sql: {EDITED}"]))

    def test_renaming_a_published_migration_fails_on_the_old_name(self) -> None:
        self.publish_and_bring("202611171000-a.sql")
        old, new = f"{SQL}/202611171000-a.sql", f"{SQL}/202611181200-a.sql"
        self.commit_on_branch("mv", old, new)

        self.assertEqual(self.check(), (1, [f"202611171000-a.sql: {EDITED}"]))

    def test_editing_a_migration_the_branch_added_passes(self) -> None:
        self.publish_on_main("202611171000-a.sql")
        self.add_on_branch("202611181200-b.sql")
        support.commit_files(self.repo, [f"{SQL}/202611181200-b.sql"], 2)

        self.assertEqual(self.check()[0], 0)

    def test_editing_a_published_sql_outside_the_migrations_passes(self) -> None:
        support.git(self.repo, "checkout", "-q", "main")
        support.commit_files(self.repo, ["tools/database/seed.sql"], 1)
        support.git(self.repo, "checkout", "-q", "change")
        support.git(self.repo, "merge", "-q", "--no-edit", "main")
        support.commit_files(self.repo, ["tools/database/seed.sql"], 2)

        self.assertEqual(self.check()[0], 0)

    def test_a_migration_dated_between_two_of_the_base_fails_naming_the_last(self) -> None:
        self.publish_on_main("202611171000-a.sql", "202611190000-c.sql")
        self.add_on_branch("202611180000-b.sql")

        code, lines = self.check()

        self.assertEqual(code, 1)
        self.assertIn("ordena antes de 202611190000-c.sql", "\n".join(lines))

    def test_a_failed_read_of_the_published_or_the_changed_migrations_fails(self) -> None:
        for argument in ("ls-tree", "--no-renames"):
            with self.subTest(argument), tempfile.TemporaryDirectory() as folder:
                env = support.git_failing_on(Path(folder), argument)

                code, lines = support.run(SCRIPT, self.repo, "main", env=env)

                self.assertEqual(code, 1)
                self.assertIn("a leitura das migrações contra a base falhou", lines)

    def test_a_base_that_does_not_exist_fails(self) -> None:
        code, lines = self.check("no-such-ref")

        self.assertEqual(code, 1)
        self.assertIn("a leitura das migrações contra a base falhou", lines)

    def test_without_a_base_the_script_fails_asking_for_it(self) -> None:
        code, lines = support.run(SCRIPT, self.repo)

        self.assertNotEqual(code, 0)
        self.assertIn("<base>", "\n".join(lines))
