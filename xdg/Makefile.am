desktopdir 	 = $(datadir)/applications
desktop_in_files = io.github.duke54.PetersPaint.desktop.in
desktop_DATA 	 = $(desktop_in_files:.desktop.in=.desktop)
@INTLTOOL_DESKTOP_RULE@

appdatadir = $(datadir)/metainfo
appdata_in_files = io.github.duke54.PetersPaint.metainfo.xml.in
appdata_DATA = $(appdata_in_files:.xml.in=.xml)
@INTLTOOL_XML_RULE@

# Describes the .pdn file type, which is not in the database of the system
mimedir = $(datadir)/mime/packages
mime_DATA = io.github.duke54.PetersPaint.xml

man_MANS = peters-paint.1

EXTRA_DIST =                                   \
       $(desktop_in_files)                     \
       $(appdata_in_files)                     \
       $(mime_DATA)                            \
       $(man_MANS)

CLEANFILES = $(desktop_DATA) $(appdata_DATA)

DISTCLEANFILES = $(desktop_DATA) $(appdata_DATA)

MAINTAINERCLEANFILES = Makefile.in
