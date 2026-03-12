# Procedual Playback Adapter for CelesteTAS

A simple **Proof of Concept** mod to showcase how CelesteTAS could be used to dynamically generate inputs on the fly while inspecting the game's data

## How do I use this?

This is only a starting template, so you're expected to tweak the given code to properly fit your needs.  
However you should start by looking at the `Prolog` and `NextFrame()` symbols in the main module class.

If you want to start/stop the playback from code, look into `Manager.EnableRun()` and `Manager.DisableRun()`.

## What am I allowed to do with this?

Since this is intented to be used a base, I'm giving this code into the **public domain**, meaning there are no restrictions on what you do with this.  
You can however still credit me, if you so choose.

However there is one thing I ask you to please not do: Please **don't upload projects using this base to public mod repositories** such as GameBanana.  
This is because CelesteTAS does not provide any stable API to achive this, meaning that a future update could cause unintended issues which would need to be fixed in your project.  
Additionally, with the way this is implemented, regular TASes will no longer play back at all, which could leave unknowing users confused.