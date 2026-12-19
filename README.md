# UChat (Lumio)

A desktop client-server messenger built in C# and WPF, developed as a team project (6 developers) at Innovation Campus of NTU "KhPI".

## Preview & Screenshots

<p align="center">
  <img src="docs/demo.gif" alt="UChat Demo" width="800">
</p>

| Main Chat | Profile | Tasks |
| :---: | :---: | :---: |
| ![Main Chat](docs/chat.png) | ![Profile](docs/profile.png) | ![Tasks](docs/tasks.png) |

## Key Features

* **Real-Time Messaging:** Direct messages, group chats, study groups, and public/private channels over a custom C# TCP client-server architecture.
* **Live Chat Experience:** Typing indicators, message reactions, pinned channels, channel discovery, message forwarding, and media/file attachments.
* **Study Workflow:** Built-in task creation with due dates, attached materials, submission tracking, and an integrated schedule view.
* **User Profiles & Customization:** Editable profiles with custom avatars, online status, role/group metadata, and theme support.
* **Persistent Storage:** Local SQLite database managed via Entity Framework Core migrations on the server side.

## My Contribution

As part of a 6-person team, I worked on:

* Implementing database persistence and chat logic using Entity Framework Core and SQLite.
* Refactoring large client and server files into modular partial classes.
* Fixing pinned channel navigation and opening flow via channel discovery.
* Assisting with WPF UI improvements and profile/account fields cleanup.

## Tech Stack

| Component | Technology |
| :--- | :--- |
| Language | C# (.NET 10) |
| UI Framework | WPF (XAML) |
| Database & ORM | SQLite, Entity Framework Core |
| Networking | TCP Sockets (Custom Client-Server Protocol) |
| Target Platform | Windows |

## Project Structure

```text
uchat/
├── docs/                  # Screenshots and demo GIF
├── Uchat.Client/          # WPF desktop client (Lumio UI)
│   ├── Assets/            # Icons and static assets
│   ├── Converters/        # XAML value converters
│   ├── Helpers/           # Client helper utilities
│   ├── Models/            # Client-side models
│   ├── Services/          # Networking and client state services
│   ├── Styles/            # Themes and WPF styles
│   ├── Views/             # Secondary views and dialogs
│   └── ChatWindow.xaml    # Main chat window and partial classes
├── Uchat.Server/          # Multi-client TCP server
│   ├── Data/              # EF Core DbContext and database entities
│   ├── Migrations/        # SQLite schema migrations
│   ├── Services/          # Server and chat business logic
│   └── Program.cs         # Server entry point (daemon mode)
├── Uchat.Shared/          # Shared networking models and protocol
│   ├── Contracts/         # Request/response DTOs
│   └── Protocol.cs        # Wire protocol definitions
└── uchat.sln              # .NET solution file
```

## Build & Run (Windows)

### 1. Requirements

* Windows 10 / 11
* [.NET 10 SDK](https://dotnet.microsoft.com/download)

### 2. Clone the repository

```powershell
git clone https://github.com/rflx747/uchat.git
cd uchat
```

### 3. Build the solution

```powershell
dotnet build
```

### 4. Start the server

```powershell
dotnet run --project Uchat.Server -- 5000
```

The server starts in daemon mode listening on port `5000` (you can pass any free port in the `1024-65535` range).

### 5. Launch the client

Run this command in a terminal using the same port as the server (you can run it multiple times to test messaging between several accounts):

```powershell
dotnet run --project Uchat.Client -- 127.0.0.1 5000
```