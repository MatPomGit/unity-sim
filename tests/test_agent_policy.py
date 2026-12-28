"""Structural regression checks for the scoped agent governance contract."""
from __future__ import annotations

import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

import yaml

ROOT = Path(__file__).resolve().parents[1]
PROFILES = ("android", "desktop", "sensor", "unity", "web")


def external_action_refs(directory):
    for workflow in sorted(directory.iterdir()):
        if workflow.suffix not in (".yml", ".yaml") or not workflow.is_file():
            continue
        document = yaml.safe_load(workflow.read_text(encoding="utf-8"))
        for job in document["jobs"].values():
            for node in (job, *job.get("steps", [])):
                if "uses" in node and not node["uses"].startswith("./"):
                    yield workflow.name, node["uses"]


class AgentPolicyTests(unittest.TestCase):
    def test_parent_and_profile_instructions_present(self):
        self.assertTrue((ROOT / "AGENTS.md").is_file())
        self.assertTrue((ROOT / ".github/AGENT_WORKFLOW.md").is_file())
        for profile in PROFILES:
            if not (ROOT / 'docs/profiles' / profile).exists():
                continue
            with self.subTest(profile=profile):
                path = ROOT / "docs/profiles" / profile / "AGENTS.md"
                self.assertTrue(path.is_file())
                content = path.read_text(encoding="utf-8")
                self.assertIn("../../../AGENTS.md", content)
                self.assertIn("../../../.github/AGENT_WORKFLOW.md", content)
                self.assertIn("README.md", content)

    def test_root_requires_evidence_and_release_boundary(self):
        policy = (ROOT / "AGENTS.md").read_text(encoding="utf-8")
        for required in ("R0", "R1", "R2", "R3", "PASS", "NOT_RUN",
                         "DoR", "DoD", "Research Autopilot",
                         "dokładnym HEAD SHA", "nie jest GitHub"):
            with self.subTest(required=required):
                self.assertIn(required, policy)

    def test_external_actions_are_pinned_to_full_commit_sha(self):
        for workflow, reference in external_action_refs(ROOT / ".github/workflows"):
            with self.subTest(workflow=workflow, action=reference):
                self.assertRegex(reference, r"^[^@]+@[0-9a-f]{40}$")

    def test_action_refs_include_yaml_flow_steps_and_reusable_workflows(self):
        with TemporaryDirectory() as work:
            folder = Path(work)
            (folder / "test.yaml").write_text(
                "jobs:\n  test:\n    steps:\n"
                "      - {uses: actions/checkout@v7}\n"
                "      - {uses: ./local-action}\n"
                "  reusable:\n    uses: owner/repo/.github/workflows/test.yml@main\n",
                encoding="utf-8",
            )
            (folder / "other.yml").write_text(
                "jobs: {test: {steps: [{uses: actions/cache@v6}]}}\n",
                encoding="utf-8",
            )
            self.assertCountEqual(
                external_action_refs(folder),
                [
                    ("test.yaml", "actions/checkout@v7"),
                    ("test.yaml", "owner/repo/.github/workflows/test.yml@main"),
                    ("other.yml", "actions/cache@v6"),
                ],
            )

    def test_workflow_makes_delivery_states_explicit(self):
        workflow = (ROOT / ".github/AGENT_WORKFLOW.md").read_text(encoding="utf-8")
        for required in ("Definition of Ready", "Definition of Done",
                         "ISSUE", "DoR", "DoD", "review", "merge",
                         "runtime", "NOT_APPLICABLE"):
            with self.subTest(required=required):
                self.assertIn(required.lower(), workflow.lower())


if __name__ == "__main__":
    unittest.main()
