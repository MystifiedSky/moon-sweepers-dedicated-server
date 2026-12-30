"""Exercise version stamping and the actual distribution allowlist in private trees."""
import hashlib
import importlib.util
import pathlib
import tempfile
import unittest
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[1]


def module(name):
    spec = importlib.util.spec_from_file_location(name, ROOT / "scripts" / f"{name}.py")
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


class Releases(unittest.TestCase):
    def test_docker_startup_defaults(self):
        self.assertNotIn(b"\r", (ROOT / "docker/entrypoint.sh").read_bytes())
        compose = (ROOT / "docker/compose.yml").read_text()
        for key in ("MOON_SERVER_PASSWORD", "MOON_WORLD_MODE", "MOON_TRACE_CREW"):
            self.assertIn(f"      {key}:", compose.splitlines())

    def test_stamping_keeps_client_and_server_versions_equal(self):
        with tempfile.TemporaryDirectory() as folder:
            root = pathlib.Path(folder)
            for name in ("Cargo.toml", "mod/MoonDedicated/MoonDedicated.csproj", "mod/MoonLoaderCompatibility/MoonLoaderCompatibility.csproj", "mod/MoonDedicated/BuildVersion.cs"):
                dest = root / name
                dest.parent.mkdir(parents=True, exist_ok=True)
                dest.write_bytes((ROOT / name).read_bytes())
            module("set-release-version").stamp(root, "0.1.57")
            for name in ("Cargo.toml", "mod/MoonDedicated/MoonDedicated.csproj", "mod/MoonLoaderCompatibility/MoonLoaderCompatibility.csproj", "mod/MoonDedicated/BuildVersion.cs"):
                self.assertIn("0.1.57", (root / name).read_text())
            with self.assertRaises(ValueError):
                module("set-release-version").stamp(root, "bad-version")

    def test_packages_include_required_files_and_exclude_private_files(self):
        packer = module("package-release")
        with tempfile.TemporaryDirectory() as folder:
            root = pathlib.Path(folder)
            packer.ROOT = root
            files = ["target/release/moon-ds.exe", "target/release/moon-server.exe", "target/release/moon-ds", "target/release/moon-server", "mod/MoonDedicated.dll", "mod/MoonLoaderCompatibility.dll", "scripts/install-client.ps1", "README.md", "LICENSE.md", "CREDITS.md", "server.properties.example", "amp/template.json"]
            files += [f"docs/{name}" for name in packer.DOCS]
            files += ["craft.json", "agent-session.jsonl", "server/game/MoonSweepers.exe", "server/data/world/private.moon", "docs/AUDIT-private.md"]
            for name in files:
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(name)
            for platform in ("windows", "linux"):
                packer.package(platform, "0.1.57", root / "dist")
            for name in ("moon-client.zip", "moon-ds-windows-x86_64.zip", "moon-ds-linux-x86_64.zip"):
                path = root / "dist" / name
                with zipfile.ZipFile(path) as bundle:
                    self.assertFalse(any("craft" in p or p.startswith("server/") or "private" in p for p in bundle.namelist()))
                    if name == "moon-ds-linux-x86_64.zip":
                        for binary in ("moon-ds", "moon-server"):
                            info = bundle.getinfo(binary)
                            self.assertEqual(info.create_system, 3)
                            self.assertEqual(info.external_attr >> 16, 0o100755)
                    if name == "moon-client.zip":
                        self.assertFalse(any(p.endswith(".exe") for p in bundle.namelist()))
                        expected = {
                            "BepInEx/plugins/MoonDedicated/MoonDedicated.dll",
                            "BepInEx/patchers/MoonDedicated/MoonLoaderCompatibility.dll",
                            *(f"BepInEx/plugins/MoonDedicated/docs/{n}" for n in ("README.md", "LICENSE.md", "CREDITS.md", "VERSION.txt")),
                        }
                        self.assertEqual({n for n in bundle.namelist() if not n.endswith("/")}, expected)
                        self.assertEqual(bundle.read("BepInEx/plugins/MoonDedicated/docs/VERSION.txt"), b"0.1.57\n")
                        self.assertIn("BepInEx/plugins/", bundle.namelist())
                        self.assertIn("BepInEx/patchers/", bundle.namelist())
                        self.assertEqual(bundle.read("BepInEx/plugins/MoonDedicated/MoonDedicated.dll"), (root / "mod/MoonDedicated.dll").read_bytes())
                        self.assertEqual(bundle.read("BepInEx/patchers/MoonDedicated/MoonLoaderCompatibility.dll"), (root / "mod/MoonLoaderCompatibility.dll").read_bytes())
                        module("verify-client-package").verify(path, "0.1.57", root)
                        # A layout regression must be rejected even with a valid ZIP/checksum.
                        bad = root / "dist/wrong-client.zip"
                        with zipfile.ZipFile(bad, "w") as broken:
                            written = set()
                            for info in bundle.infolist():
                                target = info.filename.replace("BepInEx/patchers/", "BepInEx/plugins/")
                                if target not in written:
                                    broken.writestr(target, bundle.read(info))
                                    written.add(target)
                        packer.checksum(bad)
                        with self.assertRaises(AssertionError):
                            module("verify-client-package").verify(bad, "0.1.57", root)

                    else:
                        self.assertIn("docs/INSTALL.md", bundle.namelist())
                        self.assertIn("mod/MoonDedicated.dll", bundle.namelist())
                        self.assertIn("mod/MoonLoaderCompatibility.dll", bundle.namelist())
                        self.assertEqual(bundle.read("VERSION.txt"), b"0.1.57\n")
                self.assertEqual(path.with_name(name + ".sha256").read_text().split()[0], hashlib.sha256(path.read_bytes()).hexdigest())


if __name__ == "__main__":
    unittest.main()
