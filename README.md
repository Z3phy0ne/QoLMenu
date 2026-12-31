# QoL Menu
A [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) plugin for creating custom menus for commands, similar to hotbars and macros.

## Getting Started
Add the [shared plugin repository](https://raw.githubusercontent.com/Z3phy0ne/ShadowRealm/main/repo.json) under Dev Plugins and Custom Repositories in Dalamud Settings, then install QoL Menu through `/xlplugins`. Open the plugin configuration with `/qolmenu`.

On first install, you will be greeted by a blank bar at the bottom of your screen, and the Demo Bar, which will showcase the various features that can be utilized. This bar will be updated over time to showcase any new features and may be freely deleted at any point, as it can be recreated by right clicking the `Import` button on the plugin config.

- Terminology
  - Bar: These are the custom menus that contain shortcuts, and are similar to hotbars
  - Shortcut: These are the buttons on a bar, and are similar to macros
  - Category: This is a shortcut that creates a popup containing more shortcuts
  - Spacer: This is a shortcut that has no function and exists specifically for information or to align other shortcuts
  - Pie: A bar brought up as a radial menu by holding a hotkey
- Navigation
  - Left click: Executes shortcuts or moves unlocked bars
  - Right click: Opens the configuration for the hovered shortcut or bar (the surrounding background)
  - Shift + Right click: Adds a new shortcut to the hovered bar or category
  - Double or Control + Left Click: Can be used on various options such as sliders to input custom amounts

You can edit the shortcuts on the Demo Bar in order to see how they function.

## Advanced Features
All of the following information is available through tooltips on the corresponding buttons or configuration inputs or in an example on the Demo Bar, but will be explained here in more detail.

### Tooltips
To add a tooltip to a shortcut, put `##` at the end of its name to use the following text as a tooltip, e.g. `Plugins##Opens the plugin installer`.

### Icons
To use an icon from the game, use `::#` as the shortcut's name, where # is the icon's ID, e.g. `::1`. These can also utilize tooltips in the same manner as above.

### Icon Arguments
Icons can have modifiers (`::x#`) which will change the way they display, these are detailed in the `Name` input tooltip when editing a shortcut with an icon. The most common use case is adding the glossy frame that the hotbar applies to all icons, i.e. `::f2914`.

### Icon Browser
This plugin comes with a built-in browser for finding various icons, it can be accessed through the magnifying glass in the corner when editing / adding shortcuts, or through `/qolmenuicons`. Clicking on these icons will copy their ID in the format `::#`, so that you can paste them into the name of shortcuts. Additionally, opening a shortcut's configuration while this menu is open will automatically change it to use the last clicked icon.

### Custom Icons
To use a custom icon, follow the instructions on the Icon Browser's `Custom` tab.

### Shortcut Mode
The mode of a shortcut can be changed so that the command is executed differently. `Incremental` will change it so that the shortcut executes the first line on the first press, the second line on the second press, and so on. `Random` will cause the shortcut to execute a random line each time instead. Categories may also have their mode changed and will no longer open a popup upon being pressed. Instead they will act like a shortcut using a different mode, except using the shortcuts contained within instead of lines.

### Bar Dock / Alignment
The dock and alignment of a bar will determine the side of the game window that the bar will position itself relative to. If you want to place a bar outside of the game, you can do so by using the `Undocked` option. This will let you drag the bar out of the game window (assuming the Dalamud option is enabled) and will change the position to be relative to the top left corner of your monitor.

### Menu colors

In the **Style** tab for a bar or the **Category** tab for a shortcut, change **Menu Color**. The color follows the menu into its Pie view. Categories inherit their parent menu color until you set a different one. **Reset** restores the inherited color or the default theme.

### Pies
By adding a hotkey to a bar, you can bring it up as a pie. Note that a bar can be hidden through `/qolmenuvisible` and its hotkey will still work.

In the bar's **Style** tab, preview the bar and Pie, replay their opening animations, set individual durations, and copy or save reusable styles. Pie geometry and label placement are configurable per bar. Scroll over a ring to rotate it. Enable rotation memory to reuse that ring's position when you reopen it during the session.

Use the arrow keys to select and Enter to confirm. Escape goes back, and Backspace cancels a held Pie. To open Pie with a controller, enable controller selection and choose a bar for L3 + R3 in **Settings**. Use the left stick, the south face button to confirm, east to go back, and north to cancel.

### Editor, search and workspaces

Open **Editor** for the menu tree, drag and drop, duplication, batch color and name changes, undo/redo, and bar locking. The editor also shows shortcut conditions, diagnostics and integrations.

Use `/qolmenufind` or assign the search hotkey in **Settings**. Search across nested categories by name, tags or aliases. Use the arrow keys and Enter to run a shortcut or open its category. Favorite and recent shortcuts are available from the same window.

In **Workspaces**, group bars and select them manually or activate them using condition sets. Higher priority wins when multiple workspaces match. Workspaces can be limited to a character, and shared bars appear in every workspace.

### Linked bundles and integrations

In **Transfer**, copy a bar together with its Pie Link targets. Preview the clipboard before importing, optionally include hotkeys and exported condition sets, and choose existing destinations for individual links. This page also repairs missing links, saves templates, and restores a single bar as a copy from a backup.

In **Editor**, use **Read GCC profiles** to create a category from a folder in the local Glamour Character Control configuration. These shortcuts run the existing `/gcc` command and are unavailable when GCC is unloaded. For a parameter prompt in any command shortcut, enter `{value}` in the command and optionally provide preset choices separated by `|`.

Dalamud plugins can use the following IPC actions with their internal plugin name.

| Channel | Arguments |
| --- | --- |
| `QoLMenu.PublishActions` | `string plugin, string json` |
| `QoLMenu.WithdrawActions` | `string plugin` |

The catalog is a JSON array, for example `[{"Name":"Open Example","Command":"/example"}]`. Users choose which published actions to add to their bars. Publish again on `QoLMenu.Initialized` and withdraw the catalog when unloading.

### Condition Sets
By adding a condition set to a bar through the plugin config's `Bar Manager` tab, it will automatically hide or reveal depending on the current game state. These can be created through the `Condition Sets` tab.

### Running Macros
To run a macro from a shortcut, use `//m#` in the command, where # is the slot of the macro, e.g. `//m99`. In order to use the shared tab of macros you need to add 100 to the slot, e.g. `//m100`.

### Custom Macros
`//m` also supports not specifying a macro slot in order to run the following commands through its own macro system.

E.g.
```
//m
/macrolock
/wait 1
/echo Macro finished
//m
```
will function identically to having a macro with those commands in individual slot #0 and just using `//m0`.

### Comments
Shortcuts support comments if you would like to add notes inside of the command, i.e. `// This is a comment`.

### Exporting / Importing
You can share a bar or shortcut by pressing the `Export` button when editing it, this will copy a block of text that you can send to another person. In order to use this block of text, simply copy it and press the `Import` button on the plugin config's `Bar Manager` tab to import the text as a bar. You may also use the `Import` button when adding a new shortcut to import all shortcuts inside of the text into a preexisting bar or category.
