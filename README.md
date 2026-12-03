# Native Splash Switch for Krita

[Инструкция на русском](README.ru.md)

Replace the artwork and optional artist credit on Krita's native startup screen. The Krita logo, version and live loading status stay in place. Your artwork appears when you launch Krita normally, including from the Start menu or by opening a project.

**Supported build:** Krita 5.3.5 (git `1706bc8`), Windows x64, installed in the standard `C:\Program Files\Krita (x64)` location. The helper checks the exact library hashes and stops before changing an unsupported build. The plugin and helper controls are in Russian.

## Install

1. Download `Native-Splash-Switch-Setup.exe` from **Releases**, close Krita and run Setup. The installer uses your Windows profile and preserves your artwork when upgrading.
2. Open **Settings → Configure Krita → Python Plugin Manager**, enable **Native Splash Switch**, then restart Krita. This setting carries over on subsequent updates.
3. Open **Tools → Scripts → Заставка Krita…**.

For a fresh install, you can also import `Native-Splash-Switch-Plugin.zip` using **Tools → Scripts → Import Python Plugin from File**. Backup any existing artwork before reimporting a ZIP. [Krita's plugin installation guide](https://docs.krita.org/en/user_manual/python_scripting/install_custom_python_plugin.html)

## Use

1. Edit `splash.kra`. Hide the guide layer and export over `splash.png` (2:1, template size 1920 × 960). The files are in the artwork folder reported by Setup. By default it is `%APPDATA%\krita\pykrita\native_splash_switch\assets`.
2. Choose **Обновить заставку** (Apply). An empty artist credit uses the stock text.
3. If Windows requests administrator approval, confirm it. Save your work and close every Krita window. The waiting dialog lists remaining process IDs, including Krita's command-line runner (`kritarunner.com`). Click **Отмена** to cancel, or wait for the result before opening Krita again. The timeout is ten minutes.
4. Choose **Вернуть штатную** (Restore) to put the stock splash back. If Krita cannot open, the same control is available in `Krita Splash Switch.exe` in the artwork folder.

Apply and Restore are manual. Applying changes invalidates the digital signatures of the modified Krita DLLs. Original DLLs are backed up beside the installed libraries and verified on restore. To uninstall, first restore the stock splash, then disable the module and remove its `.desktop` file and module folder from `pykrita` with Krita closed. Keep a copy of your artwork if you want to reuse it.

## Build and package

Run `./build.ps1` on Windows x64 with the Windows .NET Framework 4.x compiler. The script creates the self-contained Setup executable and the plugin ZIP in `dist/`. The GitHub Actions workflow builds both as an artifact. Attach those two files to a GitHub Release when publishing.

`plugin/` contains the Python extension and its in-app help. `src/` contains the Windows helper and installer. `assets/` contains the green artwork and the editable template. The release package excludes stock Krita DLLs, backups and local settings.

## Credits

Built with help from OpenAI Codex (GPT-6.2 Sol).
