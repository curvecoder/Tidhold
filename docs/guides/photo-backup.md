# Back up a phone's photos to Tidhold

[Documentation](../README.md) · [Version française](photo-backup.fr.md)

Tidhold has no phone app of its own. A WebDAV app on the phone sends new photos and videos to a folder of your home,
on its own, in the background. The Tidhold web app, which can be installed on the phone's home screen, is for browsing
and for sending photos by hand.

## Before you start

- WebDAV must be switched on by the administrator. When it is, the account page shows an **App passwords** section.
- The phone reaches Tidhold at the same address as your browser, over Wi-Fi or mobile data, through the reverse proxy
  in front of the server.

## Create an app password

The phone app signs in with an app password, never with your account password. An app password opens your files over
WebDAV only, and you can revoke it at any time, for example when the phone is lost.

1. Open your account page, from your initials at the top of the screen and **My account**, then go to the
   **App passwords** section.
2. Type a name that tells the device, for example `Phone photos`, and choose **Create an app password**.
3. Copy the password at once: it is shown only this time.

The same section shows the address and the user name to give the app.

## Settings to give the app

| Setting in the app | Value |
|--------------------|-------|
| Server address | `https://<your domain>/dav/`, as shown in the **App passwords** section |
| User name | Your Tidhold user name, as shown in the same section |
| Password | The app password |
| Remote folder | A folder of your home, for example `Photos/Phone`. Create it first in the Files screen. |

A folder shared with you is reached at `https://<your domain>/dav-shares/` instead, if you may write in it.

## Choose an app

These apps are made by third parties. The Tidhold project neither makes nor endorses them, and the names of their
settings change between apps and versions. Look for a WebDAV server or account, then an automatic upload from the camera
folder to the remote folder.

- **Android**: FolderSync (a WebDAV account, then a folder pair that sends the camera folder to the remote folder on a
  schedule), or PhotoSync (a WebDAV target with automatic transfer).
- **iPhone and iPad**: PhotoSync (a WebDAV target with automatic transfer). iOS limits work in the background, so the
  app may send new photos only when it is opened or when the phone charges.
- **A copy by hand**: open Tidhold in the phone's browser or the installed app, go to the folder, and choose **Upload
  photos**, which opens the gallery or the camera. The Files app of iOS connects to SMB servers, not to WebDAV without
  another app.

## What to expect

- **Large videos**: a file larger than `Tidhold:Files:MaximumUploadBytes` (10 GiB by default) is refused, and the
  reverse proxy must accept bodies as large (`client_max_body_size`). See [the configuration reference](../configuration.md#files)
  and [Running Tidhold behind Nginx Proxy Manager](../operations/nginx-proxy-manager.md).
- **Several files at once**: Tidhold runs at most `Tidhold:Files:MaximumConcurrentUploadsPerUser` uploads per account at
  a time (4 by default) and refuses the others with `429`. Set the app to one or two transfers at a time.
- **Storage limit**: photos count in your storage. An upload over your limit is refused with `507`.
- **Deletions are not mirrored**: a backup app sends new photos and leaves Tidhold alone when you delete one on the
  phone. An app set to mirror deletions (a two-way sync) deletes in Tidhold too. Those files go to your trash, where they
  stay for the retention period set by the administrator.
- **A photo sent again** replaces the file and keeps the earlier content as a version.
- **iPhone photos in HEIC** are stored as sent, but most browsers cannot show them. Ask the app or iOS to send JPEG if you
  want to see them in Tidhold (Settings > Camera > Formats > Most Compatible on iOS).
- **A wrong app password** counts as a failed sign-in for the phone's address. After several, the address is held back
  for a while, like a browser.

## Install Tidhold on the phone

Installed, Tidhold opens from the home screen in its own window, without the browser's address bar.

- **Android, with Chrome**: open your Tidhold address, then the menu, then **Install app** (or **Add to home screen**).
  The account page also shows **Install the app** when the browser offers it.
- **iPhone and iPad, with Safari**: open your Tidhold address, then **Share**, then **Add to Home Screen**.

The installed app keeps only the application itself on the phone, never your files, folders or photos. Without a
connection it still opens and says that the server cannot be reached. Signing out also clears that copy.
