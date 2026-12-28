namespace ProtogenCameraOverlays;

/// <summary>The settings window's Help tab: short instructions, as (heading, text) pairs.</summary>
internal static class OverlayHelp
{
    public static readonly (string Heading, string Text)[] Topics =
    {
        ("WHAT IT DOES",
            "Draws a themed overlay over camera pictures: a camera block's own full-screen view, LCDs of the Camera LCD plugin, Target View's window, and Virtual Displays' camera screens.\n" +
            "- It only draws. It aims, locks and fires nothing, and shows only what your game already knows.\n" +
            "- Each picture has its own switch and its own style of marks on the Settings tab. Hold the mouse on any setting for what it does.\n" +
            "- Ctrl+Alt+O opens this window in game. Changes apply at once."),

        ("RANGE AND TARGETS",
            "- The range shows only while the camera looks at a target your ship has already locked. Without a lock it reads ----.\n" +
            "- The readouts in Target View's window, the weapon icons and the live gun state need WeaponCore in the world."),

        ("CROSSHAIR AND RAILGUNS",
            "- A camera that looks the way the ship flies gets a crosshair. Nose marker is its third person partner: where the ship's nose points.\n" +
            "- The brackets mark the 5 degrees each way your fixed railguns steer on their own. IN ARC: the locked target is inside them and within 10 km.\n" +
            "- A small mark per gun under the crosshair: solid is ready, with a core loaded, with a dot loading, struck through empty. TRACK: a gun holds a target."),

        ("WEAPON ICONS UNDER THE TARGET WINDOW",
            "- One per weapon. Green: ready. Amber: loaded or loading. Red: empty. Grey: off, broken or not known.\n" +
            "- Letters: RDY ready, LD loaded, RLD reloading, MT empty, NR not ready, OFF off or broken, HOT slowed by heat, OVH overheated.\n" +
            "- To name a weapon over its icon, put a line in its Custom Data: overlay label = RG1 (up to 4 letters)."),

        ("HUD STRIPS",
            "- While you fly a ship with WeaponCore weapons, two panels sit above the toolbar, locked on or not: an icon per weapon, and the ammo your weapons load with how many are on board.\n" +
            "- Ammo on board counts the ship's inventories and the weapons' own, and grids on its rotors and pistons, not ships docked by connector. Amber: not enough for one more load in each gun that uses it. Red NONE: none left.\n" +
            "- Turn either off with HUD strips on the Settings tab. Drag them in the Target View preview to move them."),

        ("SECOND SCREEN",
            "- The 2nd Screen tab puts up to three windows on another monitor, shared with the other Protogen plugins' windows: Target View, Weapon Status and Ammo on Board. Switch any window on or off under Windows. They never open on the monitor the game is on.\n" +
            "- Target View shows Target View's picture of your locked target with the overlay over it. Under Target View shows, switch each part on or off.\n" +
            "- The picture is as sharp as Target View's window in the game. It needs Target View showing a target.\n" +
            "- Hide until needed keeps a window away until it has something to show. The buttons along the top of the second screen show or hide each window for now.\n" +
            "- With two or more monitors to use, the strip above each window sends it to the previous or next one, or hides it.\n" +
            "- Drag the windows in the tab's preview, or use Edit on 2nd screen, to move and size them. They snap to a grid."),

        ("MOVING THINGS",
            "- The preview is your whole screen. Pick Camera view or Target View above it, then drag the frame to move it or its corner to resize it.\n" +
            "- Over Target View, blue outlines are other plugins' panels and grey ones the game's HUD. Dashed: only up for a while. Faint: hidden now."),

        ("ONE LCD ON ITS OWN",
            "Put a line in the LCD's Custom Data, beside the camera's name:\n" +
            "- overlay = off\n" +
            "- overlay = ProtoHex (a style of marks)\n" +
            "- overlay theme = Tachi (a theme's colours and marks)"),

        ("IF SOMETHING'S WRONG",
            "- A picture has no overlay: check Overlays on and that picture's own switch. (plugin not found) means the plugin it draws over isn't loaded.\n" +
            "- The theme seems stuck (on Classic, say): Follow the 3D Star Map is on, so the map's theme is used. Picking a theme turns that off.\n" +
            "- No crosshair on a camera: it looks more than 2 degrees away from the way your seat faces.\n" +
            "- The settings file is Storage\\ProtogenCameraOverlays.ini in the game's AppData folder."),

        ("BUGS, QUESTIONS AND REQUESTS",
            "- Join the Protogen Systems Discord with the Discord button below, or at discord.gg/7385kKGj8T.\n" +
            "- For a bug, say what you were doing and what happened. A screenshot or your game log helps; check the log for personal details before you post it."),
    };
}
