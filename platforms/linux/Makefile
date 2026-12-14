CC      ?= gcc
CFLAGS  ?= -std=c99 -O2 -Wall -Wextra -Wpedantic
LDFLAGS ?= -s
PREFIX  ?= /usr/local
BINDIR  := $(DESTDIR)$(PREFIX)/bin
APPDIR  := $(DESTDIR)$(PREFIX)/share/applications

TARGET  := lyricsmeter
SRC     := lyricsmeter.c

.PHONY: all debug install uninstall clean size

all: $(TARGET)

$(TARGET): $(SRC)
	$(CC) $(CFLAGS) -o $@ $< $(LDFLAGS)

debug:
	$(CC) -std=c99 -g -O0 -Wall -Wextra -Wpedantic -fsanitize=address,undefined -o $(TARGET) $(SRC)

install: $(TARGET)
	install -d "$(BINDIR)"
	install -m 0755 $(TARGET) "$(BINDIR)/$(TARGET)"
	install -m 0755 lyricsmeter-media "$(BINDIR)/lyricsmeter-media"
	install -d "$(APPDIR)"
	install -m 0644 lyricsmeter.desktop "$(APPDIR)/lyricsmeter.desktop"

uninstall:
	rm -f "$(BINDIR)/$(TARGET)"
	rm -f "$(BINDIR)/lyricsmeter-media"
	rm -f "$(APPDIR)/lyricsmeter.desktop"

size: $(TARGET)
	ls -lh $(TARGET) && size $(TARGET)

clean:
	rm -f $(TARGET)
