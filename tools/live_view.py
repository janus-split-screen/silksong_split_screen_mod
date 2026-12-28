#!/usr/bin/env python3
"""A window on your own desktop that shows what the invisible test games are doing: live_view.py [DEV folder ...]"""
import os, sys, gi
gi.require_version("Gtk", "4.0")
gi.require_version("Gdk", "4.0")
from gi.repository import Gdk, GLib, Gtk

share = os.path.expanduser("~/.local/share")
devs = sys.argv[1:] or [os.path.join(share, "ss_dev"), os.path.join(share, "ss_devb")]

def build(app):
    win = Gtk.ApplicationWindow(application=app, title="Split screen tests (live)", default_width=1280, default_height=420)
    row = Gtk.Box(spacing=6, homogeneous=True)
    views = []
    for dev in devs:
        open(os.path.join(dev, "live.on"), "w").close()
        column = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        picture = Gtk.Picture(vexpand=True, hexpand=True)
        label = Gtk.Label(label=os.path.basename(dev))
        column.append(picture); column.append(label); row.append(column)
        views.append([dev, picture, label, 0])

    def refresh():
        for view in views:
            dev, picture, label, seen = view
            path = os.path.join(dev, "live.jpg")
            try:
                changed = os.stat(path).st_mtime_ns
                if changed != seen:
                    picture.set_paintable(Gdk.Texture.new_from_filename(path))
                    view[3] = changed
                age = GLib.get_real_time() / 1e6 - changed / 1e9
                label.set_label(os.path.basename(dev) + ("" if age < 3 else f"  (no new picture for {age:.0f} s)"))
            except (OSError, GLib.Error):
                label.set_label(os.path.basename(dev) + "  (waiting for the game)")
        return True

    def closed(_):
        for dev in devs:
            try: os.remove(os.path.join(dev, "live.on"))
            except OSError: pass
        return False

    win.connect("close-request", closed)
    win.set_child(row); win.present()
    GLib.timeout_add(250, refresh)

app = Gtk.Application()
app.connect("activate", build)
app.run([])
