import os

app = os.environ["CATQUEST_APP"]
files = [app]
symlinks = {"Applications": "/Applications"}
icon = app + "/Contents/Resources/PlayerIcon.icns"
background = os.path.abspath("layout.png")
window_rect = ((180, 130), (640, 360))
icon_locations = {"Cat Quest.app": (158, 196), "Applications": (482, 196)}
icon_size = 104
text_size = 14
format = "ULFO"
show_toolbar = False
show_sidebar = False
show_status_bar = False
show_pathbar = False
