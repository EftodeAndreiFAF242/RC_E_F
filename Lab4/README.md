# Lab 4: A Message Broker

Publishers send messages to a **topic** (`grades`, `news`, ...). The **broker** gives each message an id (1, 2, 3, ... in each topic) and the time, keeps it, puts it in a queue, and a background task delivers it to every **subscriber** of that topic. Publishers and subscribers only know the broker's address, never each other.

- **Part 1 (grades 5-7):** the broker speaks HTTP: a REST API with JSON, built on `HttpListener` (no web framework).
- **Part 2 (grades 8-10):** the same broker speaks gRPC: a contract in `broker.proto` and a stream for each subscriber.

Both brokers use the same core (`BrokerCore`): topics, queue, delivery, disk and tokens. Only the way the programs talk is different.

```
 Publisher ──POST / Publish──►┌──────────────── Broker ────────────────┐
 (teacher)                    │ lock topic: id, time, save to disk      │
                              │      │                                  │
 Publisher ──POST / Publish──►│      ▼                                  │
 (ana)                        │   the queue ──► delivery task ──┐       │
                              │                                 │       │
                              │   mailbox of each subscriber ◄──┘       │
                              └──────┬───────────────┬─────────────────┘
                                     ▼               ▼
                               Subscriber       Subscriber      (open HTTP answer / gRPC stream)
```

## What is where

| Folder / file | What it is |
|---|---|
| `BrokerCore/MessageBroker.cs` | publish, subscribe, list topics, the queue and the delivery task |
| `BrokerCore/Topic.cs`, `Message.cs`, `Subscriber.cs` | a topic (messages + subscribers + lock), a message, a subscriber with its mailbox |
| `BrokerCore/Storage.cs` | Task 2: one file per topic, `data/<topic>.json`, written through a temporary file |
| `BrokerCore/Tokens.cs` | Task 3: `tokens.json`, who may publish to which topics |
| `BrokerCore/Log.cs`, `Addresses.cs` | the log (screen + `broker.log`), this computer's IP addresses |
| `Part1_Http/HttpBroker` | Part 1 broker: `Program.cs` (HttpListener loop), `HttpApi.cs` (the 3 requests) |
| `Part1_Http/HttpPublisher`, `HttpSubscriber` | Part 1 clients (HttpClient) |
| `Part2_Grpc/broker.proto` | Part 2 contract, shared by the 3 gRPC programs |
| `Part2_Grpc/GrpcBroker` | Part 2 broker: `Program.cs` (Kestrel, HTTP/2), `BrokerService.cs` (the 3 calls) |
| `Part2_Grpc/GrpcPublisher`, `GrpcSubscriber` | Part 2 clients (Grpc.Net.Client) |
| `allow_lan.ps1` | run once, as admin, on the broker's laptop so other computers can connect |

## Build

Needs the .NET 10 SDK. From the `RC_E_F` folder:

```
dotnet build RC_E_F.slnx
```

Or open `RC_E_F.slnx` in Visual Studio 2026. NuGet packages: `Newtonsoft.Json` (both parts), `Grpc.AspNetCore` (gRPC broker), `Grpc.Net.Client` + `Google.Protobuf` + `Grpc.Tools` (gRPC clients). `Grpc.Tools` generates the C# code from `broker.proto` at every build.

## Run Part 1 (HTTP)

Use 3 or more terminals (PowerShell). **Start the broker from its own folder**: it keeps `data/`, `tokens.json` and `broker.log` in the folder it runs in.

```
# terminal 1: the broker (port 8080)
cd Lab4\Part1_Http\HttpBroker
dotnet run -- 8080

# terminal 2: a subscriber of "grades"
dotnet run --project Lab4\Part1_Http\HttpSubscriber -- http://localhost:8080 grades

# terminal 3: a publisher to "grades", as "teacher"
dotnet run --project Lab4\Part1_Http\HttpPublisher -- http://localhost:8080 grades teacher
```

The publisher asks for a token first. The first time the broker starts, it makes `tokens.json` next to itself with three publishers and random tokens. Open that file and copy a token:

| publisher | may publish to |
|---|---|
| `teacher` | `grades`, `news` |
| `ana` | `news` |
| `admin` | every topic (`*`) |

Then every line you type in the publisher is published, and the subscriber shows it:

```
[grades] teacher: Lab 3 grades are online   (#17, 20:41:07)
```

The list of topics: the subscriber without a topic (`... HttpSubscriber -- http://localhost:8080`), or `http://localhost:8080/topics` in a browser.

**In Visual Studio:** pick the project and its profile in the green Run list (for example `HttpPublisher` / `teacher -> grades`), then Ctrl+F5. To start several at once: right-click the solution → Configure Startup Projects → Multiple startup projects. The profiles already start the broker in its own folder.

With curl (Git Bash):

```
curl -i http://localhost:8080/topics
curl -N http://localhost:8080/topics/grades/stream
curl -i -X POST http://localhost:8080/topics/grades/messages \
     -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
     -d '{"sender":"teacher","body":"Lab 3 grades are online"}'
```

## Run Part 2 (gRPC)

The same, on port 50051:

```
cd Lab4\Part2_Grpc\GrpcBroker
dotnet run -- 50051

dotnet run --project Lab4\Part2_Grpc\GrpcSubscriber -- http://localhost:50051 grades
dotnet run --project Lab4\Part2_Grpc\GrpcPublisher -- http://localhost:50051 grades teacher
dotnet run --project Lab4\Part2_Grpc\GrpcSubscriber -- http://localhost:50051          (ListTopics)
```

## Two laptops (for the defense)

1. Both laptops on the same Wi-Fi or phone hotspot.
2. On the **broker's laptop**, once: right-click `allow_lan.ps1` → Run with PowerShell → Yes (admin). It lets `HttpListener` listen on every network card (`netsh http add urlacl`) and opens ports 8080 and 50051 in the firewall. Without it, the HTTP broker says `on http://localhost:8080/ only`.
3. Start the broker. It prints `this computer's IPs: Wi-Fi 10.231.137.45, vEthernet (WSL) 172.x.x.x`. Give the other laptop the **Wi-Fi** one (vEthernet is a virtual card).
4. On the **other laptop** (with .NET 10 and this repo): `http://10.231.137.45:8080` (or `:50051` for gRPC) instead of `http://localhost:...`.
5. Don't test with ping: Windows blocks ping even when the ports are open. Use the subscriber's topic list instead.

Demo for Task 1: two subscribers of `news` (one on each laptop) and two publishers on `news` at the same time (`teacher` and `ana`, one on each laptop). Every message gets a different id, and both subscribers show all of them in the same order.

## Part 1: the HTTP API

| Request | What it does | Answer |
|---|---|---|
| `POST /topics/{topic}/messages` | queues a message | `202 Accepted` + the message |
| `GET /topics/{topic}/stream` | new messages, as they arrive | `200 OK`, an answer that stays open |
| `GET /topics` | the topics, and their sizes | `200 OK` |

A publish sends `{"sender":"teacher","body":"Lab 3 grades are online"}` and gets back:

```
{"id":17,"topic":"grades","sender":"teacher","body":"Lab 3 grades are online","time":"2026-12-02T18:41:07.512Z"}
```

**The stream:** `Content-Type: application/x-ndjson` (one JSON message per line) with `Transfer-Encoding: chunked`, because the answer has no end and so no `Content-Length`. The first line is empty: it makes `HttpListener` send the headers at once. Subscribers skip empty lines.

**Two extras, so a reconnect loses nothing:** the header `X-Last-Id` says the last id when you subscribed, and `?after=16` also sends the stored messages after id 16 before the new ones. A subscriber that loses the broker asks again every 2 s with `?after=<the last id it showed>`.

`GET /topics` answers `[{"topic":"grades","size":17,"subscribers":2}, ...]`.

**Errors** (each one is logged, and the broker keeps running):

| Code | When |
|---|---|
| 400 Bad Request | bad JSON, no sender or body, a bad topic name (allowed: 1-40 of `a-z 0-9 - _`), a bad `after` |
| 401 Unauthorized + `WWW-Authenticate: Bearer` | publish without a token, or with an unknown one |
| 403 Forbidden | a good token, but a topic it may not publish to |
| 404 Not Found / 405 Method Not Allowed (+ `Allow`) | an unknown address / a wrong method |
| 413 Content Too Large | a request over 64 KB |
| 415 Unsupported Media Type | a publish that is not `application/json` |
| 500 Internal Server Error | a bug or a disk error; logged, the broker keeps running |

## Part 2: the gRPC contract

`broker.proto` has the 3 calls from the lab sheet: `Publish` (unary: one request, one answer), `Subscribe` (server streaming: one request, a stream that stays open) and `ListTopics`. It also has the messages: `PublishRequest {topic, sender, body}`, `PublishReply {id, time}`, `SubscribeRequest {topic, optional after}`, and `ListTopicsReply` with `TopicInfo {topic, size, subscribers}`. `Message` is the one from the sheet. Metadata takes the place of headers: the token goes in `authorization: Bearer <token>`, and the broker answers a subscribe with `last-id`.

| Status | When |
|---|---|
| `Unauthenticated` | no token, or an unknown one |
| `PermissionDenied` | a good token, but a topic it may not publish to |
| `InvalidArgument` | a bad topic name, no sender or body |
| `Unavailable` | (on the client) the broker is not running |
| `DeadlineExceeded` | (on the client) no answer within the 10 s time limit |

## How each task is done

**Task 1: Publish and deliver.**
- `MessageBroker.Publish` locks the topic, gives the message the next id and the time (UTC), saves it, puts it in the queue (`Channel<Message>`) and returns at once. The broker answers 202 without waiting for any subscriber.
- `MessageBroker.DeliverAsync` is the delivery task: it takes the messages out of the queue in order, and drops each one in the **mailbox** of every subscriber of its topic. Each open answer (HTTP) or stream (gRPC) has a loop that sends its own mailbox. This is the outbox idea from Lab 2. A slow or dead subscriber only blocks itself.
- **Producers and consumer:** the requests are the producers, the delivery task is the consumer.
- **Many clients at once:** every HTTP request runs on its own task (`Task.Run`), and Kestrel does the same for gRPC. The shared data is protected: `ConcurrentDictionary` for the topics, `lock (topic.Lock)` for a topic's messages and subscribers, `Channel` for the queues.
- **Never the same id:** the id is given inside the lock, so two publishers can't both read `LastId` at the same moment. The message enters the queue inside the same lock, so the queue has them in id order.
- **A subscriber that is gone:** writing to it fails (HTTP), or its call is cancelled (gRPC). The broker logs it, removes it, and the others keep getting messages.

**Task 2: Restarts.**
- `Storage.Save` writes the whole topic to `data/<topic>.json.tmp`, flushes it to the disk, then `File.Move(temp, path, true)` puts it in the place of the old file. A rename is one step, so a broker killed at any moment leaves either the old file or the new one, never half of one.
- A message is saved **before** the broker answers 202, so an accepted message is never lost.
- At start, `Storage.LoadAll` reads every file. Since the next id is `LastId + 1`, the ids go on.
- Subscribers reconnect by themselves with `after`, so they also get any message that was accepted but not yet delivered when the broker died.

**Task 3: Strangers.**
- `tokens.json` has, for each token, the publisher's name and its topics. `Tokens.Find` reads `Authorization: Bearer <token>` (Part 1) or the metadata `authorization` (Part 2).
- No token or an unknown one gives 401 + `WWW-Authenticate: Bearer` / `Unauthenticated`. A topic it may not publish to gives 403 / `PermissionDenied`.
- `tokens.json` is in `.gitignore` (Lecture 8: tokens never go into git). Each broker makes its own file, with random tokens, the first time it starts.
- Subscribing needs no token: only publishing is protected.

## The log

One line per request and per delivery: time, client, what, topic, message id, result. On the screen and in `broker.log`:

```
20:59:16.334 | [::1]:51719           | GET /topics/news/stream      | news       | -     | 200 OK, subscribed
20:59:16.622 | [::1]:51721           | POST /topics/news/messages   | news       | #1    | 202 Accepted (token of ana)
20:59:16.625 | [::1]:51719           | deliver                      | news       | #1    | ok
20:59:19.121 | [::1]:52132           | POST /topics/grades/messages | grades     | -     | 403 Forbidden: ana may not publish to grades
20:59:19.782 | [::1]:51720           | deliver                      | news       | #302  | failed: subscriber gone, forgotten
```

`[::1]` is localhost in IPv6; a client on the other laptop shows up with its Wi-Fi IP.

## Limits

- Every publish rewrites the whole topic file. That's fine for thousands of messages, but a real broker appends to a log file instead.
- Mailboxes have no size limit. A subscriber that stops reading, but never disconnects, makes its mailbox grow.
- A subscriber that closes its connection politely is noticed at the second write after it left: the first write still lands in the computer's TCP buffer. A killed one is noticed at the next write.
- This is HTTP and HTTP/2 without TLS, so tokens travel in clear text. A real broker uses HTTPS (Lecture 8).

## C# words used here

- **`async` / `await`**: wait for something (the network, a queue) without holding a thread.
- **`Task.Run(...)`**: run a method in the background, on the thread pool.
- **`Channel<T>`**: a thread-safe queue for async code (the async version of `BlockingCollection` from Lab 2). `Writer.TryWrite` puts an item in, and `await foreach (... in Reader.ReadAllAsync())` takes items out and waits when the queue is empty.
- **`lock (x) { ... }`**: only one thread at a time can be inside for the same `x`.
- **`ConcurrentDictionary<K,V>`**: a dictionary many threads may use at once. `GetOrAdd` finds a value or adds a new one in one step.
- **`HttpListener`**: the HTTP server of the standard library (on Windows, it uses http.sys).
- **`HttpClient`**: the HTTP client. `HttpCompletionOption.ResponseHeadersRead` returns as soon as the headers arrive, without waiting for the end of the body.
- **`[JsonProperty("id")]`**: the name of this property in JSON (Newtonsoft.Json).
- **`JObject.Parse`**: reads JSON without a class, like `message["sender"]`.
- **`long?`**: a `long` that may also be `null` (here: "no after").
- **`override`**: our own version of a method of the base class (`Broker.BrokerBase`, generated from the proto).
- **`RpcException` / `StatusCode`**: how a gRPC call fails, with a status like `PermissionDenied`.
- **`Metadata`**: the headers of a gRPC call.
- **`AddSingleton`**: ASP.NET Core creates `BrokerService` itself, and passes it the one broker and the one token list we registered.
