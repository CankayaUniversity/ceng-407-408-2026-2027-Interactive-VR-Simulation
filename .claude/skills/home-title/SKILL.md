---
name: home-title
description: Check or change the title that stands in the 3D scene on Dryrun's home screen. Use after adding or regenerating a scene, after changing the title text, HomeFraming, HomeTitle or the home layout, or when someone says the home screen looks wrong for a scene (title hidden, subject cut off, empty view).
---

# Home title

The title on the home screen is a 3D object in the scene. Nothing is set by hand per scene: when a scene loads, the app

1. picks the view (`HomeFraming`): it circles what the overview looks at, draws each view at 96x54, drops views whose
   right side shows too little of the subject, and keeps the one with the calmest left side;
2. places the letters (`HomeTitle`) above the buttons, in front of the wall, and moves them nearer while anything hides them;
3. fades each title (`HomeTitle.Fade`) while the camera glides between stops, so only the one that stands right is seen;
4. picks ink or white for the motto and the "Dryrun" name from the brightness behind them (`HomeFraming.Bright`).

## Check every scene

Close Dryrun, build, then take one sheet of all scenes (about 15 s each):

```powershell
.\desktop-tools\Build-Windows.ps1
.\desktop-tools\Show-HomeScreens.ps1
```

`-Match <part of the folder name>` checks one scene, `-Theme dark` the dark theme. Read `Builds\HomeScreens\sheet.png`:
left is the opening view (the camera is still coming down, so the title sits a little low), right the first tour stop.

For each scene look for:
- the title whole and readable, the buttons right under it, nothing busy behind it;
- the subject on the right half, not cut off and not empty background;
- the motto and "Dryrun" readable.

## When a scene is wrong

Fix the rule, not the scene, then run the whole sheet again: a change that helps one scene often breaks another.

| What you see | Where |
|---|---|
| empty or dull view | `HomeFraming.SubjectShare`, `SubjectArea` |
| busy background behind the title | `HomeFraming.TitleArea`, `Degrees`, `Distances` |
| subject too central or cut off | `HomeFraming.SubjectX`, `SubjectY`; for tour stops `HomeTour.PointX`, `PointY` |
| part of the title hidden | the retry loop in `HomeTitle.StandAt` |
| letters too heavy or too flat | `HomeTitle` `Depth`, `Side`, `Shadow` |
| title too big, collides with the buttons | `HomeScreen.Layout`, `TitleGap` |

Finish with the Unity tests `NavigationTests` and `StudioShellTests`, and show the owner the sheet before committing a
visible change.
