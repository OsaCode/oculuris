# Fenêtre du .dmg, lue par dmgbuild : l'application à gauche, Applications à droite, une flèche entre les deux.
application = defines["app"]  # noqa: F821
format = "UDZO"
filesystem = "HFS+"
files = [application]
symlinks = {"Applications": "/Applications"}
# Pas de hide_extensions : cela marque l'application et rend sa signature invalide. Le Finder masque déjà « .app ».
icon = "icone.icns"
background = "dmg/fond.png"
window_rect = ((240, 200), (600, 420))
default_view = "icon-view"
show_status_bar = show_tab_view = show_toolbar = show_pathbar = show_sidebar = False
icon_size = 112
text_size = 13
icon_locations = {"Oculuris.app": (150, 185), "Applications": (450, 185)}
