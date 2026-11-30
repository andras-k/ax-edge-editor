# AX Edge Editor – working notes

## Git workflow (agreed with the owner, 2026-11-30)

- Never commit straight to `master`. Every feature or fix gets its own branch from an up-to-date `master`:
  `feat/<short-name>` or `fix/<short-name>` (also `docs/…`, `ci/…`, `chore/…`).
- Commit messages and PR titles use [Conventional Commits](https://www.conventionalcommits.org/):
  `feat: …` (new feature → minor version before 1.0), `fix: …` (patch), `docs:`, `ci:`, `chore:`, `refactor:`, `test:` (no release).
- Push the branch and open a pull request whose **title** is the conventional message – the PR is squash-merged, so the
  title becomes the single commit on `master` and the changelog entry. CI (`ci.yml`) must pass.
- The owner reviews and merges PRs. Don't merge them, and ask before pushing.
- Releases: release-please keeps a "chore(master): release x.y.z" PR open; merging it (owner) tags the version, creates the
  GitHub release and attaches the Windows zip (`release.yml`). Never create tags or releases by hand.

## Safety rules for the hardware

- Writing to the unit is allowed, but every slot that gets overwritten is backed up first (`ProgramSaver`, `SlotBackups`).
- Ask before running anything that touches the real AX-Edge beyond reading or the Temporary Program.
- The screenshot tool and tests use the virtual unit only (`virtualOnly`, `--offline`); never let them reach hardware.
- Never commit `backups/`, `captures/` (may contain Bluetooth pairing keys), Roland PDFs or their text dumps – the repo is public.

## Code conventions

- UI texts live in `src/AxEdgeEditor.App/Resources/Strings.resx` (English) and `Strings.cs.resx` (Czech); add every new
  text to both. Core/Midi messages are English.
- The default .NET `.gitignore` ignores `Backup*/`; `src/**/Backup/` is re-included – check `git status --ignored` when adding folders.
- While the user's app is running, build tools into a separate `-p:OutDir=…` to avoid locked files.
