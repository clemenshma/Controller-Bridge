# Controller-Bridge
Turns controller buttons into held keyboard keys. Made for using a Peiker as push-to-talk in IVAO Aurora, works with any game controller and any program. It works with any joystick, gamepad, button box or USB adapter that Windows lists as a game controller, and with any program that accepts a keyboard key. It is not associated with IVAO.  
Hold a controller button, and Windows sees a held keyboard key.
Why
I wanted to use a Peiker TM110 as push-to-talk in Aurora, the ATC client for IVAO. The Peiker´s USB adapter shows up in Windows as a game controller, but I needed a key press, in my case right Ctrl. Peiker Bridge sits in between and does just that.
Nothing in it is specific to Peiker, IVAO or Aurora. It works with any joystick, gamepad, button box or USB adapter that Windows lists as a game controller, and with any program that accepts a keyboard key: Discord, TeamSpeak, simulators, games and so on.
Usage
Download and start `PeikerBridge.exe`. There is nothing to install.
Click Controller and press the button on your device.
Click Tastatur (keyboard) and press the key you want. The default is right Ctrl.
Set the same key as push-to-talk in your program.
The key stays down for as long as you hold the button. The bridge also works in the background, so you can minimize it.
Use the + in the bottom left to add more binds. All of them are active at the same time. Right-click a number to remove it. Changes are saved automatically.
Good to know
Windows 10 or 11, 64-bit. The interface is in German.
If your game or program runs as administrator, start Peiker Bridge as administrator too. Otherwise Windows blocks the key presses.
Only the first 32 buttons of each controller are supported.
Pause and Num Lock can't be used as target keys.
Settings are stored in the registry under `HKEY\_CURRENT\_USER\\Software\\PeikerBridge`.
Build
It is a single C# file, and the compiler that comes with Windows is enough:
```
C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe /target:winexe PeikerBridge.cs
```
This is a private project and not affiliated with Peiker or IVAO.
