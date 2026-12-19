# Tray flyout menu

Move the pointer over the WorkOps icon in the Windows notification area to open
the existing Hotnavs, WorkOps links, Hotclicks, and Quick Launch menu without
clicking. Keep moving slightly over the icon for the short hover dwell
(about 350 milliseconds).

Move into the flyout to use it. The menu stays open while the pointer is over it
or any visible nested submenu. When the pointer leaves all menus, it closes
after about half a second, allowing time to cross a small gap between menus.

Left click still opens or closes the menu. Right click still opens the same
menu. Escape and clicking elsewhere continue to dismiss it.

To return to click-only behavior, open **Settings > Interface > System Tray**
and clear **Open tray menu on hover**. This setting defaults to on and is read
on the next menu open, with no restart required. With the option off, menus
opened by clicking do not use the hover-leave auto-close behavior.

## Hover detection

Windows notification icons do not provide a mouse-leave event. WorkOps treats
250 milliseconds without a mouse-move event over the icon as leaving it, so a
perfectly stationary pointer may not open the menu. Clicking always works.
