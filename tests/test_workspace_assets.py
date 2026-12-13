from pathlib import Path
import re
import unittest


ROOT = Path(__file__).resolve().parents[1]
PAGE = ROOT / "assets" / "workspace" / "index.html"


class WorkspaceAssetTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.html = PAGE.read_text(encoding="utf-8")

    def test_workspace_keeps_required_dom_hooks(self):
        required_ids = {
            "repo", "import", "files", "filename", "save", "content", "welcome",
            "status", "dashboard", "community", "refresh", "export",
            "dashboardPanel", "communityPanel", "communitySearch",
            "communityLanguage", "communityList", "shareProject",
        }
        found_ids = set(re.findall(r'\\bid="([^"]+)"', self.html))
        self.assertTrue(required_ids.issubset(found_ids), required_ids - found_ids)

    def test_workspace_has_no_remote_script_or_stylesheet_dependency(self):
        self.assertIsNone(re.search(r'<script[^>]+src=["\']https?://', self.html, re.I))
        self.assertIsNone(re.search(r'<link[^>]+href=["\']https?://', self.html, re.I))

    def test_keyboard_focus_and_reduced_motion_are_supported(self):
        self.assertIn(":focus-visible", self.html)
        self.assertIn("prefers-reduced-motion:reduce", self.html)

    def test_workspace_keeps_localhost_security_copy(self):
        self.assertIn("127.0.0.1 only", self.html)
        self.assertIn("Everything runs locally", self.html)


if __name__ == "__main__":
    unittest.main()
