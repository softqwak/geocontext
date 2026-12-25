"""Проверки файлов переносимой версии для Windows без запуска сервера."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[1]
WINDOWS = ROOT / "deploy/portable/windows"


class Portable(unittest.TestCase):
    def read(self, path):
        return path.read_text(encoding="utf-8-sig")

    def test_launcher_files(self):
        for name in ("Start.cmd", "Stop.cmd", "start-portable.ps1", "stop-portable.ps1", "README.txt"):
            self.assertTrue((WINDOWS / name).is_file(), name)
        self.assertIn("start-portable.ps1", self.read(WINDOWS / "Start.cmd"))
        self.assertIn("stop-portable.ps1", self.read(WINDOWS / "Stop.cmd"))

    def test_launcher_starts_both_services_without_docker(self):
        launcher = self.read(WINDOWS / "start-portable.ps1")
        for marker in (
            "GeoContext.Web.dll",
            "CyberCore.API.dll",
            "dotnet.exe",
            "runtime",
            "ASPNETCORE_URLS",
            "https://localhost:",
            "GEOCONTEXT_DATA_ROOT",
            "LocalOrigin",
            "LocalAgents__0__Url",
            "CYBERCORE_AGENT_NAME",
            "CYBERCORE_AGENT_PASSWORD",
            "CYBERCORE_DB_PATH",
            "credentials.txt",
            "password.txt",
            "portable.pfx",
            "CurrentUser",
        ):
            self.assertIn(marker, launcher)
        self.assertNotIn("docker", launcher.lower())

    def test_build_publishes_both_apps_with_one_shared_runtime(self):
        build = self.read(ROOT / "scripts/build-portable.ps1")
        self.assertIn("GeoContext.Web.csproj", build)
        self.assertIn("CyberCore.API.csproj", build)
        self.assertIn("CyberCore.Blazor.csproj", build)
        self.assertIn("--self-contained false", build)
        self.assertIn("host\\fxr", build)
        self.assertIn("Microsoft.NETCore.App", build)
        self.assertIn("Microsoft.AspNetCore.App", build)
        self.assertIn("win-x64", build)
        self.assertIn("Start.cmd", build)
        self.assertNotIn("--self-contained true", build)

    def test_application_keeps_container_defaults_and_supports_data_root(self):
        program = self.read(ROOT / "src/GeoContext.Web/Program.cs")
        storage = self.read(ROOT / "src/GeoContext.Web/Hosting/StoragePaths.cs")
        self.assertIn("StoragePaths.Read", program)
        self.assertIn("GEOCONTEXT_DATA_ROOT", storage)
        self.assertIn('"/data"', storage)
        self.assertIn('"/keys"', storage)
        self.assertIn('"/audit"', storage)


if __name__ == "__main__":
    unittest.main()
