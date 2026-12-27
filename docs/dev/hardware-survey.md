# The hardware survey

Which devices run Triforge well, from the speed tests that players choose to share.

**What the player decides.** The option **Share speed test results** (SYSTEM) is off, and turning it on asks first, with the list of what
is sent. Off, the game sends nothing and keeps nothing to send. On, each finished speed test is sent by itself
(`src/Triforge/Host/SpeedTest/SurveySender.cs`); without internet it waits in the profile (`speed-test-unsent.json`) for the next
start. **Reset** in the options turns it off.

**What is sent.** What `speed-test.json` holds: `DeviceInfo` and the results. No name, account, identifier, place, path or time.
Two tests of the same device cannot be told to be one player's.

**Where it goes.** The game holds no key to the repository: a key in a public program is anybody's. It fills in a form instead:

1. A Google Form with one question, a **paragraph**, not required to sign in, email addresses **not collected**, one answer per person **off**.
   Its owner sees the answers and when they came; the form shows no network address.
2. In `SurveySender.cs`: `Form`, the form's address with `/formResponse` in place of `/viewform`; `Field`, its question's name (`entry.` and a
   number, in the form's page or its pre-filled link). While they are empty the option is not shown.
3. The form's answers linked to a sheet, and that sheet published as CSV (File, Share, Publish to web): its address in the
   repository's variable `SURVEY_CSV` (Settings, Secrets and variables, Actions, Variables).
4. Once a day `.github/workflows/hardware-survey.yml` runs `tools/scripts/survey_table.py`: the new answers, checked (anybody can write to
   a form), go in `docs/survey/results.csv` and in the table `docs/survey/README.md`, with the day alone of when they came.

**Trying it.** `--TF_SURVEY=<port>` sends to `http://127.0.0.1:<port>/` in the form's place, and `--TF_SPEEDTEST=<frame>` runs the test.
