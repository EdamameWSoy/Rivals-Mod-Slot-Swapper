MOD SLOT SWAPPER 2.2.1
Move your Marvel Rivals skin mods to a different skin slot.
Works with Project Galacta mods and standard ~mods.

INSTALL
1. Put ModSlotSwapper.exe in its own folder somewhere you can write to, such as
   a new folder on your Desktop. Avoid Program Files.
2. Run it. It creates the files it needs next to itself.
3. If your game is not found, click Settings and pick your Paks folder:
   ...\MarvelRivals\MarvelGame\Marvel\Content\Paks

USE
1. Close Marvel Rivals.
2. Choose Project Galacta or Standard ~mods.
3. Select a mod, pick a new skin, click "Set skin".
4. Click "Swap skins".
To undo, select the mod and click "Restore backup".

REQUIREMENTS
- Windows 10 or 11.
- No internet needed to swap. retoc and the Rivals build of retoc are built
  into the app, which unpacks them into a "Tools" folder. When online, the app
  checks GitHub for a newer version at startup.
- Standard mods: the game must be on an NTFS drive.
- Project Galacta mods: open Project Galacta Companion and click
  "Write to game" first.

NOTES
- The first scan of standard mods can take a while. Later scans are cached.
- Backups are saved in "pg_backups" and "standard_backups" next to the app.
  Keep these folders if you move or update the app.
- Windows may warn about an unsigned app. Click "More info", then "Run anyway",
  if you got the file from the official download page.

UPDATING FROM 1.0.1
Move "pg_backups" and "standard_backups" from the old "other" folder next to
ModSlotSwapper.exe, so your earlier swaps can still be restored.

CREDITS
retoc by Truman Kilen and Archengius (MIT): https://github.com/trumank/retoc
Rivals retoc from repak-rivals by natimerry and others (MIT or Apache-2.0):
https://github.com/natimerry/repak-rivals
The Rivals tool includes the Oodle compression library, which belongs to
Epic Games and is not covered by those licenses.
License files are unpacked into the "Tools" folder with each tool.
