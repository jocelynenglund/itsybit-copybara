# CopyBara

A capybara in the corner of your screen that keeps what you want to paste later. *Bara* is Swedish for "just". So: just copy.

<img src="docs/copybara.png" width="360" alt="A brown capybara with a small pile of notes under it. A speech bubble shows all of one note's text.">

- It rests as an outline at the bottom of your screen. Point at it and its pile comes up.
- Copy a text or a picture, then press **Keep what I copied**.
- Click a note and it's copied again, ready to paste.
- Give a note a name, a description, tags, or a date to use it by. Search finds all of that; `#tag` finds a tag.
- The eye reads a long text out in a speech bubble.
- A picture can also give you the location of its file, to paste in a terminal or a file picker.

I made it because I missed the clipboard history Windows had, and I always need to copy something for later.

It never watches your clipboard. It only keeps what you give it, in a folder on your computer, and it never goes online.
The files aren't encrypted, so it's not the place for passwords.

## Get it

Download for Linux: **https://apps.itsybit.se/copybara/**

Made and tried on Ubuntu 24.04 with GNOME. Windows and Mac versions will follow once somebody has tried them.

## Let your scripts add notes

```
copybara send post.txt --from "My script" --name "Friday's post" --use-by 2027-01-08
```

Works whether CopyBara is open or not. There's no command that reads the pile. More: `copybara send --help`

## Build it

You need the .NET 10 SDK. It's C# with [Avalonia](https://avaloniaui.net).

- Try it with a pile of its own: `dotnet run --project src/CopyBara -- --folder /tmp/pile`
- Test: `dotnet test` (`SHOTS=$PWD/shots dotnet test` also saves pictures)
- Install on Linux, no sudo: `./install.sh`, and `./install.sh --remove` to take it away
- Build the .deb: `./package-linux.sh`

## How it works

What happened is a list of events in `events.jsonl`, and the pile is worked out from it (`src/CopyBara/Pile.cs`).
What you kept is in `things/`, one file each, so what you throw away is really deleted.
Both are in `~/.local/share/CopyBara`.

## License

MIT
