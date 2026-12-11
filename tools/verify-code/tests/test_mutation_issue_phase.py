"""Tests for the phase of the issue of the nightly mutation: the label and the milestone of the
phase that the area file of the module declares, in a new issue and in the one still open, and the
milestone of the maintenance when there is no phase."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from ci import mutation_issue
from steps import areas_doc

from . import support
from .test_mutation_nightly import RUN, TITLE, TITLE_UNREPORTED, FakeGitHub

MODULE = "Core.Alpha"
OTHER = "Core.Aaa"
LABEL = "fase-02"
MILESTONE = "Fase 2 — Custódia e cifra"
MAINTENANCE = "Manutenção (fora das fases)"
PHASES = ["Fase 1 — Fundação verificável", MILESTONE, "Fase 10 — O segundo domínio"]
MILESTONES = [*PHASES, MAINTENANCE]


def options(call: list[str]) -> dict[str, str]:
    """The value each option of a `gh` call takes, the file of the body aside."""
    found = {name: call[at + 1] for at, name in enumerate(call) if name.startswith("--")}
    found.pop("--body-file", None)
    return found


class PhaseTests(unittest.TestCase):
    def setUp(self) -> None:
        holder = tempfile.TemporaryDirectory()
        self.addCleanup(holder.cleanup)
        self.root = Path(holder.name)
        self.reports = self.root / "relatorios"
        support.write(self.reports / "a", "modulo.txt", f"{MODULE}@1/2\n")
        patched = mock.patch.object(mutation_issue, "ROOT", self.root)
        patched.start()
        self.addCleanup(patched.stop)

    def declare(self, phase: int | None) -> None:
        """The area of the module with ``phase``, if any, after another area of phase 9."""
        rows = (f"| {name} | `{name}` | 90 % | sim | crítica |" for name in (OTHER, MODULE))
        support.write_areas(self.root, "\n".join(rows))
        for name, value in ((OTHER, 9), (MODULE, phase)):
            path = self.root / areas_doc.FOLDER / f"{name}.md"
            line = "" if value is None else f"- Fase: {value}\n"
            path.write_text(path.read_text("utf-8") + line, encoding="utf-8")

    def file(self, github: FakeGitHub) -> int:
        return mutation_issue.main([str(self.reports), RUN, json.dumps([f"{MODULE}@1/2"])], github)

    def edited(self, phase: int | None = 2, **held: object) -> list[dict[str, str]]:
        """The options of each edit of the open issue of the module, which holds ``held``."""
        self.declare(phase)
        issue: dict[str, object] = {"number": 7, "title": TITLE, "milestone": None, **held}
        github = FakeGitHub(open_issues=[issue], milestones=MILESTONES)
        self.assertEqual(self.file(github), 0)
        self.assertEqual([call[3] for call in github.asked("comment")], ["7"])
        self.assertEqual({call[3] for call in github.asked("edit")} - {"7"}, set())
        return [options(call) for call in github.asked("edit")]

    def test_a_new_issue_takes_the_label_and_the_milestone_of_the_phase(self) -> None:
        self.declare(2)
        github = FakeGitHub(milestones=MILESTONES)

        self.assertEqual(self.file(github), 0)

        expected = {"--title": TITLE, "--label": LABEL, "--milestone": MILESTONE}
        self.assertEqual([options(call) for call in github.asked("create")], [expected])

    def test_phase_1_does_not_take_the_milestone_of_phase_10(self) -> None:
        self.declare(1)
        github = FakeGitHub(milestones=MILESTONES[::-1])

        self.file(github)

        self.assertEqual(options(github.asked("create")[0])["--milestone"], MILESTONES[0])

    def test_a_module_without_phase_opens_its_issue_in_the_maintenance(self) -> None:
        self.declare(None)
        github = FakeGitHub(milestones=MILESTONES)

        self.assertEqual(self.file(github), 0)

        expected = {"--title": TITLE, "--milestone": MAINTENANCE}
        self.assertEqual([options(call) for call in github.asked("create")], [expected])

    def test_a_run_with_no_report_opens_its_issue_in_the_maintenance(self) -> None:
        github = FakeGitHub(milestones=MILESTONES)

        mutation_issue.main([str(self.root / "ausente"), RUN, "[]"], github)

        expected = {"--title": TITLE_UNREPORTED, "--milestone": MAINTENANCE}
        self.assertEqual([options(call) for call in github.asked("create")], [expected])

    def test_a_phase_whose_milestone_is_not_found_opens_the_issue_in_the_maintenance(self) -> None:
        self.declare(2)
        github = FakeGitHub(milestones=[PHASES[0], MAINTENANCE])

        self.assertEqual(self.file(github), 0)

        expected = {"--title": TITLE, "--label": LABEL, "--milestone": MAINTENANCE}
        self.assertEqual([options(call) for call in github.asked("create")], [expected])

    def test_milestones_github_cannot_list_open_the_issue_with_no_milestone(self) -> None:
        self.declare(2)
        github = FakeGitHub(milestones=MILESTONES, refuses="api")

        self.assertEqual(self.file(github), 0)

        expected = {"--title": TITLE, "--label": LABEL}
        self.assertEqual([options(call) for call in github.asked("create")], [expected])

    def test_the_open_issue_of_a_module_without_phase_takes_the_maintenance(self) -> None:
        self.assertEqual(self.edited(phase=None), [{"--milestone": MAINTENANCE}])

    def test_the_open_issue_in_the_maintenance_takes_the_phase_the_area_declares(self) -> None:
        held = {"title": MAINTENANCE}

        self.assertEqual(
            self.edited(milestone=held), [{"--add-label": LABEL, "--milestone": MILESTONE}]
        )
        self.assertEqual(self.edited(phase=None, milestone=held), [])

    def test_the_issue_born_in_the_maintenance_with_its_label_is_put_right_the_next_night(
        self,
    ) -> None:
        held = self.edited(labels=[{"name": LABEL}], milestone={"title": MAINTENANCE})

        self.assertEqual(held, [{"--milestone": MILESTONE}])

    def test_without_an_open_maintenance_the_issue_opens_with_no_milestone(self) -> None:
        for phase, links in ((None, {}), (2, {"--label": LABEL})):
            self.declare(phase)
            github = FakeGitHub(milestones=PHASES[:1])

            self.assertEqual(self.file(github), 0)

            created = [options(call) for call in github.asked("create")]
            self.assertEqual(created, [{"--title": TITLE, **links}])

    def test_the_open_issue_takes_both_links_beside_the_comment(self) -> None:
        self.assertEqual(self.edited(), [{"--add-label": LABEL, "--milestone": MILESTONE}])

    def test_a_refused_link_fails_after_the_comment(self) -> None:
        self.declare(2)
        github = FakeGitHub(open_issues=[{"number": 7, "title": TITLE}], refuses="edit")

        self.assertEqual(self.file(github), 1)
        self.assertEqual(len(github.asked("comment")), 1)

    def test_the_open_issue_takes_only_the_link_it_lacks(self) -> None:
        labelled = self.edited(labels=[{"name": "bug"}, {"name": LABEL}])
        dated = self.edited(milestone={"title": MILESTONE})

        self.assertEqual(labelled, [{"--milestone": MILESTONE}])
        self.assertEqual(dated, [{"--add-label": LABEL}])

    def test_the_open_issue_with_both_links_is_not_edited(self) -> None:
        linked = self.edited(labels=[{"name": LABEL}], milestone={"title": MILESTONE})

        self.assertEqual(linked, [])

    def test_the_phase_the_open_issue_already_has_wins_over_the_one_of_the_module(self) -> None:
        self.assertEqual(
            self.edited(labels=[{"name": "fase-10"}]), [{"--milestone": MILESTONES[2]}]
        )
        self.assertEqual(
            self.edited(milestone={"title": MILESTONES[0]}), [{"--add-label": "fase-01"}]
        )


class RepositoryTests(unittest.TestCase):
    def test_the_phase_comes_from_the_area_files_of_the_repository(self) -> None:
        self.assertEqual(mutation_issue.ROOT, support.VERIFY_CODE.parents[1])
