# Telesales tour

A real run on 2026-12-05 (times are UTC). Nothing below was edited except for the headings and the `#` comments, which the driving script printed.

## Setup

A throwaway Postgres 18.6 container, migrated with `Platform.Migrate`. Rows left over from the test runs were cleared first (`TRUNCATE calls, acting_audit, leads, campaigns` as `postgres`).

The host ran in Production against that container:

```
ConnectionStrings__platform-server="Host=127.0.0.1;Port=55435"
PLATFORM_DB_SECRET=<16+ characters>
ASPNETCORE_ENVIRONMENT=Production
Platform__ApiKey=<operator key>
ASPNETCORE_URLS=http://127.0.0.1:5203
Platform__Orleans__SiloPort=21125 Platform__Orleans__GatewayPort=40014
dotnet run --no-launch-profile --project src/Platform.Host -c Release
```

The Orleans ports were moved off the defaults only so that this host would not collide with other hosts on the same machine.

This host has no directory module, so the only identity is the operator key. Every call below is the operator, acting as the agents alice, bob, carol and dave with `--agent`. That is why each of those calls appears in the audit. A plain `telesales.agent` being refused `--agent` (403, exit 4) is covered by the endpoint and property tests, not by this tour.

## Part 1: plat over HTTP

`PLAT_URL=http://127.0.0.1:5203`, `PLAT_KEY=<operator key>`, `plat` from `src/Platform.Cli/bin/Release/net10.0/plat`.

```
$ plat status
platform     http://127.0.0.1:5203/
you          operator (break-glass key: you see every module)
environment  Production

  ● pingpong
  ● telesales

$ plat telesales campaigns add Spring renewals
campaign  01a24609-99fe-79e3-8cf0-40102d24159b
name      Spring renewals
active    yes
created   2026-12-05 11:49

$ plat telesales campaigns add Autumn upsell --inactive
campaign  01a24609-9b1a-7cac-8c47-61bee62c816e
name      Autumn upsell
active    no
created   2026-12-05 11:49

$ plat telesales campaigns add spring renewals
error: name: That name is taken.
(exit 3)

$ plat telesales campaigns list
id                                    name             active  created
01a24609-99fe-79e3-8cf0-40102d24159b  Spring renewals  yes     2026-12-05 11:49
01a24609-9b1a-7cac-8c47-61bee62c816e  Autumn upsell    no      2026-12-05 11:49

$ plat telesales leads add Ada Byron --campaign 01a24609-99fe-79e3-8cf0-40102d24159b --phone +44 20 7946 0001 --company Analytical Ltd
lead         01a24609-9d58-7333-a467-2f2a56ec79a5
name         Ada Byron
company      Analytical Ltd
phone        +44 20 7946 0001
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      
lease until  

$ plat telesales leads add Grace Hopper --campaign 01a24609-99fe-79e3-8cf0-40102d24159b --phone +1 (555) 010-0002 --company Cobol Inc
lead         01a24609-9df9-70ed-afb5-9268224aad3a
name         Grace Hopper
company      Cobol Inc
phone        +1 (555) 010-0002
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      
lease until  

$ plat telesales leads add Alan Turing --campaign 01a24609-99fe-79e3-8cf0-40102d24159b --phone +44 161 496 0003
lead         01a24609-9eb0-71f4-a9c4-c5f9085ad6f6
name         Alan Turing
company      
phone        +44 161 496 0003
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      
lease until  

$ plat telesales leads add Edsger Dijkstra --campaign 01a24609-9b1a-7cac-8c47-61bee62c816e --phone +31 20 555 0004
lead         01a24609-9f47-7843-9e48-de5dc7484339
name         Edsger Dijkstra
company      
phone        +31 20 555 0004
status       new
campaign     01a24609-9b1a-7cac-8c47-61bee62c816e
callback at  
held by      
lease until  

$ plat telesales leads add Nobody --campaign 01a24609-99fe-79e3-8cf0-40102d24159b --phone call me
error: phone: A phone number is 3 to 32 characters: digits, spaces, '+', '-', '(' or ')', with at least 3 digits.
(exit 3)

$ plat telesales leads list
id                                    name             company         phone              status  held by
01a24609-9d58-7333-a467-2f2a56ec79a5  Ada Byron        Analytical Ltd  +44 20 7946 0001   new
01a24609-9df9-70ed-afb5-9268224aad3a  Grace Hopper     Cobol Inc       +1 (555) 010-0002  new
01a24609-9eb0-71f4-a9c4-c5f9085ad6f6  Alan Turing                      +44 161 496 0003   new
01a24609-9f47-7843-9e48-de5dc7484339  Edsger Dijkstra                  +31 20 555 0004    new

# alice and bob each take a lead; asking again returns the same lead

$ plat telesales leads next --agent alice
lead         01a24609-9d58-7333-a467-2f2a56ec79a5
name         Ada Byron
company      Analytical Ltd
phone        +44 20 7946 0001
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      alice
lease until  2026-12-05 11:59

$ plat telesales leads next --agent alice
lead         01a24609-9d58-7333-a467-2f2a56ec79a5
name         Ada Byron
company      Analytical Ltd
phone        +44 20 7946 0001
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      alice
lease until  2026-12-05 11:59

$ plat telesales leads next --agent bob
lead         01a24609-9df9-70ed-afb5-9268224aad3a
name         Grace Hopper
company      Cobol Inc
phone        +1 (555) 010-0002
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      bob
lease until  2026-12-05 11:59

$ plat telesales leads card --agent alice
agent        alice
lead         Ada Byron
campaign     Spring renewals
company      Analytical Ltd
phone        +44 20 7946 0001
status       new
lease until  2026-12-05 11:59
id           01a24609-9d58-7333-a467-2f2a56ec79a5
No telephony: dial is a timer and an outcome form. Call the number yourself, then log the outcome.

# bob cannot log a call on the lead alice holds

$ plat telesales calls log 01a24609-9d58-7333-a467-2f2a56ec79a5 --outcome won --seconds 30 --agent bob
error: lead: You do not hold this lead: its lease ran out or another agent has it. Take the next lead.
(exit 3)

# a callback needs a time, in the future

$ plat telesales calls log 01a24609-9d58-7333-a467-2f2a56ec79a5 --outcome callback --seconds 95 --agent alice
error: callbackAt: A callback needs a time to call back.
(exit 3)

$ plat telesales calls log 01a24609-9d58-7333-a467-2f2a56ec79a5 --outcome callback --seconds 95 --callback 2020-01-01T09:00:00Z --agent alice
error: callbackAt: The callback time must be in the future.
(exit 3)

$ plat telesales calls log 01a24609-9d58-7333-a467-2f2a56ec79a5 --outcome callback --seconds 95 --notes Busy, call back in a minute --callback 2026-12-05T11:50:42Z --agent alice
logged callback (95 s) on Ada Byron; status now callback

$ plat telesales calls log 01a24609-9df9-70ed-afb5-9268224aad3a --outcome connected --seconds 240 --notes Wants a quote --agent bob
logged connected (240 s) on Grace Hopper; status now contacted

# the callback is not due yet, so alice gets a fresh lead; the inactive campaign stays out

$ plat telesales leads next --agent alice
lead         01a24609-9eb0-71f4-a9c4-c5f9085ad6f6
name         Alan Turing
company      
phone        +44 161 496 0003
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      alice
lease until  2026-12-05 11:59

$ plat telesales calls log 01a24609-9eb0-71f4-a9c4-c5f9085ad6f6 --outcome no-answer --seconds 25 --agent alice
logged no-answer (25 s) on Alan Turing; status now contacted

# carol gets the lead bob called earlier: the inactive campaign stays out of the queue

$ plat telesales leads next --agent carol
lead         01a24609-9df9-70ed-afb5-9268224aad3a
name         Grace Hopper
company      Cobol Inc
phone        +1 (555) 010-0002
status       contacted
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      carol
lease until  2026-12-05 11:59

$ plat telesales calls log 01a24609-9df9-70ed-afb5-9268224aad3a --outcome connected --seconds 130 --notes Send pricing --agent carol
logged connected (130 s) on Grace Hopper; status now contacted

$ plat telesales campaigns set 01a24609-9b1a-7cac-8c47-61bee62c816e --name Autumn upsell
campaign  01a24609-9b1a-7cac-8c47-61bee62c816e
name      Autumn upsell
active    yes
created   2026-12-05 11:49

# with Autumn switched on, carol gets its never-called lead ahead of leads called before

$ plat telesales leads next --agent carol
lead         01a24609-9f47-7843-9e48-de5dc7484339
name         Edsger Dijkstra
company      
phone        +31 20 555 0004
status       new
campaign     01a24609-9b1a-7cac-8c47-61bee62c816e
callback at  
held by      carol
lease until  2026-12-05 11:59

$ plat telesales calls log 01a24609-9f47-7843-9e48-de5dc7484339 --outcome lost --seconds 60 --notes Not interested --agent carol
logged lost (60 s) on Edsger Dijkstra; status now lost

# wait until the callback is due (2026-12-05T11:50:42Z)

# now the due callback comes first, ahead of the other open leads

$ plat telesales leads next --agent bob
lead         01a24609-9d58-7333-a467-2f2a56ec79a5
name         Ada Byron
company      Analytical Ltd
phone        +44 20 7946 0001
status       callback
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  2026-12-05 11:50
held by      bob
lease until  2026-12-05 12:00

$ plat telesales leads card --agent bob
agent        bob
lead         Ada Byron
campaign     Spring renewals
company      Analytical Ltd
phone        +44 20 7946 0001
status       callback
lease until  2026-12-05 12:00
id           01a24609-9d58-7333-a467-2f2a56ec79a5
  2026-12-05 11:49  alice  callback  95 s  Busy, call back in a minute
No telephony: dial is a timer and an outcome form. Call the number yourself, then log the outcome.

### A2UI lead card over HTTP
$ curl -s -H "Authorization: Bearer $PLAT_KEY" "$PLAT_URL/api/telesales/agent/lead-card?agent=bob" | jq -c ".[2]"
{"version":"1.0","updateDataModel":{"surfaceId":"lead-card","path":"/","value":{"agent":"bob","holding":true,"headline":"Ada Byron","campaign":"Spring renewals","company":"Analytical Ltd","phone":"+44 20 7946 0001","status":"callback","leaseUntil":"2026-12-05T12:00:43.752152+00:00","lead":"01a24609-9d58-7333-a467-2f2a56ec79a5","history":[{"at":"2026-12-05T11:49:27.922662+00:00","agent":"alice","outcome":"callback","seconds":95,"notes":"Busy, call back in a minute"}],"telephony":"No telephony: dial is a timer and an outcome form. Call the number yourself, then log the outcome."}}}

$ plat telesales calls log 01a24609-9d58-7333-a467-2f2a56ec79a5 --outcome won --seconds 410 --notes Signed for 12 months --agent bob
logged won (410 s) on Ada Byron; status now won

# then the lead called longest ago

$ plat telesales leads next --agent bob
lead         01a24609-9eb0-71f4-a9c4-c5f9085ad6f6
name         Alan Turing
company      
phone        +44 161 496 0003
status       contacted
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      bob
lease until  2026-12-05 12:00

$ plat telesales calls log 01a24609-9eb0-71f4-a9c4-c5f9085ad6f6 --outcome won --seconds 180 --agent bob
logged won (180 s) on Alan Turing; status now won

$ plat telesales leads next --agent bob
lead         01a24609-9df9-70ed-afb5-9268224aad3a
name         Grace Hopper
company      Cobol Inc
phone        +1 (555) 010-0002
status       contacted
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      bob
lease until  2026-12-05 12:00

# bob holds the last open lead, so alice finds nothing waiting

$ plat telesales leads next --agent alice
error: lead: No lead is waiting.
(exit 2)

$ plat telesales leads list
id                                    name             company         phone              status     held by
01a24609-9d58-7333-a467-2f2a56ec79a5  Ada Byron        Analytical Ltd  +44 20 7946 0001   won
01a24609-9df9-70ed-afb5-9268224aad3a  Grace Hopper     Cobol Inc       +1 (555) 010-0002  contacted  bob
01a24609-9eb0-71f4-a9c4-c5f9085ad6f6  Alan Turing                      +44 161 496 0003   won
01a24609-9f47-7843-9e48-de5dc7484339  Edsger Dijkstra                  +31 20 555 0004    lost

$ plat telesales calls list
id                                    when              agent  lead                                  outcome    seconds  notes
01a24609-a8f4-7d8a-adca-575aceef25db  2026-12-05 11:49  alice  01a24609-9d58-7333-a467-2f2a56ec79a5  callback   95       Busy, call back in a minute
01a24609-a9bb-7d1a-ac6b-f58cc69e64db  2026-12-05 11:49  bob    01a24609-9df9-70ed-afb5-9268224aad3a  connected  240      Wants a quote
01a24609-ab0a-7c58-a319-0f3bc64ec435  2026-12-05 11:49  alice  01a24609-9eb0-71f4-a9c4-c5f9085ad6f6  no-answer  25
01a24609-acfc-761f-8b53-3049c3f8d693  2026-12-05 11:49  carol  01a24609-9df9-70ed-afb5-9268224aad3a  connected  130      Send pricing
01a24609-aeb4-79bd-bf14-665125069245  2026-12-05 11:49  carol  01a24609-9f47-7843-9e48-de5dc7484339  lost       60       Not interested
01a2460a-d2a6-76d6-819f-0067ce34af6d  2026-12-05 11:50  bob    01a24609-9d58-7333-a467-2f2a56ec79a5  won        410      Signed for 12 months
01a2460a-d4a7-7293-8d50-ee05f7e69ab1  2026-12-05 11:50  bob    01a24609-9eb0-71f4-a9c4-c5f9085ad6f6  won        180

$ plat telesales panel
day            2026-12-05
calls          7
connects       6
wins           2
conversion     33.3 %
callbacks due  0
talk           1140 s

agent  calls  connects  wins  talk s  conversion
alice  2      1         0     120     0.0 %
bob    3      3         2     830     66.7 %
carol  2      2         0     190     0.0 %

calls per hour (UTC): 00:0 01:0 02:0 03:0 04:0 05:0 06:0 07:0 08:0 09:0 10:0 11:7 12:0 13:0 14:0 15:0 16:0 17:0 18:0 19:0 20:0 21:0 22:0 23:0

$ plat telesales audit
id                                    when              actor     as     action    subject
01a24609-a143-7c81-adec-c2c07468f356  2026-12-05 11:49  operator  alice  next      01a24609-9d58-7333-a467-2f2a56ec79a5
01a24609-a1fa-7e8d-aea8-c0a8209c7bd4  2026-12-05 11:49  operator  alice  next      01a24609-9d58-7333-a467-2f2a56ec79a5
01a24609-a291-72c6-98fb-f1c239b56de3  2026-12-05 11:49  operator  bob    next      01a24609-9df9-70ed-afb5-9268224aad3a
01a24609-a609-7bf3-918f-4caacbce7dfd  2026-12-05 11:49  operator  alice  card      01a24609-9d58-7333-a467-2f2a56ec79a5
01a24609-a6f4-77bd-9e54-8dea2398957f  2026-12-05 11:49  operator  bob    log-call  01a24609-9d58-7333-a467-2f2a56ec79a5
01a24609-a8f2-7909-9e16-d3942e620758  2026-12-05 11:49  operator  alice  log-call  01a24609-9d58-7333-a467-2f2a56ec79a5
01a24609-a9ba-776e-aa2e-45824ff2f722  2026-12-05 11:49  operator  bob    log-call  01a24609-9df9-70ed-afb5-9268224aad3a
01a24609-aa6b-7c4b-b795-97c7e9df80ea  2026-12-05 11:49  operator  alice  next      01a24609-9eb0-71f4-a9c4-c5f9085ad6f6
01a24609-ab08-7cb6-9027-5e7b79eeb1a3  2026-12-05 11:49  operator  alice  log-call  01a24609-9eb0-71f4-a9c4-c5f9085ad6f6
01a24609-aba9-7a76-952e-de323edbe26a  2026-12-05 11:49  operator  carol  next      01a24609-9df9-70ed-afb5-9268224aad3a
01a24609-acfb-7adb-90fc-3f76c4d7441b  2026-12-05 11:49  operator  carol  log-call  01a24609-9df9-70ed-afb5-9268224aad3a
01a24609-ae17-7d4e-8f76-f88c7a2bb1d0  2026-12-05 11:49  operator  carol  next      01a24609-9f47-7843-9e48-de5dc7484339
01a24609-aeb3-7000-a5a2-6533b85bcc4b  2026-12-05 11:49  operator  carol  log-call  01a24609-9f47-7843-9e48-de5dc7484339
01a2460a-d12a-71cb-b6b6-233e8751357e  2026-12-05 11:50  operator  bob    next      01a24609-9d58-7333-a467-2f2a56ec79a5
01a2460a-d1f4-7362-81b7-260ce2763263  2026-12-05 11:50  operator  bob    card      01a24609-9d58-7333-a467-2f2a56ec79a5
01a2460a-d21d-7025-9421-bdc903b0e706  2026-12-05 11:50  operator  bob    card      01a24609-9d58-7333-a467-2f2a56ec79a5
01a2460a-d2a5-723e-abe2-60455c5b92fa  2026-12-05 11:50  operator  bob    log-call  01a24609-9d58-7333-a467-2f2a56ec79a5
01a2460a-d34a-7385-925d-6e4747fd3a0c  2026-12-05 11:50  operator  bob    next      01a24609-9eb0-71f4-a9c4-c5f9085ad6f6
01a2460a-d4a6-74b8-81ea-15f76e7f2aea  2026-12-05 11:50  operator  bob    log-call  01a24609-9eb0-71f4-a9c4-c5f9085ad6f6
01a2460a-d54e-736f-a6ac-6586fd4f7592  2026-12-05 11:50  operator  bob    next      01a24609-9df9-70ed-afb5-9268224aad3a
01a2460a-d5da-79dc-8b08-8a1de2895c45  2026-12-05 11:50  operator  alice  next

$ plat telesales leads get 00000000-0000-7000-8000-000000000000
error: lead: No lead with that id.
(exit 2)

```

## Part 2: plat straight to Postgres, no host

`PLAT_URL=postgres://127.0.0.1:55435`, `PLATFORM_DB_SECRET` set, `PLAT_KEY` unset. `plat` binds `TelesalesOps` over `TelesalesStore` with the `telesales_app` login and acts as the operator. It sees the rows written over HTTP in part 1.

```
$ plat status
platform  postgres://127.0.0.1:55435/
binding   local: every module runs inside plat, as operator

$ plat telesales campaigns list
id                                    name             active  created
01a24609-99fe-79e3-8cf0-40102d24159b  Spring renewals  yes     2026-12-05 11:49
01a24609-9b1a-7cac-8c47-61bee62c816e  Autumn upsell    yes     2026-12-05 11:49

$ plat telesales leads add Barbara Liskov --campaign 01a24609-99fe-79e3-8cf0-40102d24159b --phone +1 617 555 0005 --company CLU Systems
lead         01a2460a-fb36-7de3-ac4d-ac281ab32f5a
name         Barbara Liskov
company      CLU Systems
phone        +1 617 555 0005
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      
lease until  

$ plat telesales leads next --agent dave
lead         01a2460a-fb36-7de3-ac4d-ac281ab32f5a
name         Barbara Liskov
company      CLU Systems
phone        +1 617 555 0005
status       new
campaign     01a24609-99fe-79e3-8cf0-40102d24159b
callback at  
held by      dave
lease until  2026-12-05 12:00

$ plat telesales calls log 01a2460a-fb36-7de3-ac4d-ac281ab32f5a --outcome won --seconds 320 --notes Logged with no host in between --agent dave
logged won (320 s) on Barbara Liskov; status now won

$ plat telesales leads list --status won --json
{"leads":[{"id":"01a24609-9d58-7333-a467-2f2a56ec79a5","campaign":"01a24609-99fe-79e3-8cf0-40102d24159b","name":"Ada Byron","company":"Analytical Ltd","phone":"\u002B44 20 7946 0001","status":"won","callbackAt":null,"heldBy":null,"leaseUntil":null,"lastCalledAt":"2026-12-05T11:50:44.133277+00:00","createdAt":"2026-12-05T11:49:24.952323+00:00"},{"id":"01a24609-9eb0-71f4-a9c4-c5f9085ad6f6","campaign":"01a24609-99fe-79e3-8cf0-40102d24159b","name":"Alan Turing","company":null,"phone":"\u002B44 161 496 0003","status":"won","callbackAt":null,"heldBy":null,"leaseUntil":null,"lastCalledAt":"2026-12-05T11:50:44.646059+00:00","createdAt":"2026-12-05T11:49:25.296089+00:00"},{"id":"01a2460a-fb36-7de3-ac4d-ac281ab32f5a","campaign":"01a24609-99fe-79e3-8cf0-40102d24159b","name":"Barbara Liskov","company":"CLU Systems","phone":"\u002B1 617 555 0005","status":"won","callbackAt":null,"heldBy":null,"leaseUntil":null,"lastCalledAt":"2026-12-05T11:50:55.47921+00:00","createdAt":"2026-12-05T11:50:54.51877+00:00"}],"next":null}

$ plat telesales panel --json
{"day":"2026-12-05","calls":8,"connects":7,"wins":3,"conversion":0.4286,"callbacksDue":0,"talkSeconds":1460,"agents":[{"agent":"alice","calls":2,"connects":1,"wins":0,"talkSeconds":120,"conversion":0},{"agent":"bob","calls":3,"connects":3,"wins":2,"talkSeconds":830,"conversion":0.6667},{"agent":"carol","calls":2,"connects":2,"wins":0,"talkSeconds":190,"conversion":0},{"agent":"dave","calls":1,"connects":1,"wins":1,"talkSeconds":320,"conversion":1}],"perHour":[0,0,0,0,0,0,0,0,0,0,0,8,0,0,0,0,0,0,0,0,0,0,0,0]}

$ plat telesales audit --limit 3
id                                    when              actor     as     action  subject
01a24609-a143-7c81-adec-c2c07468f356  2026-12-05 11:49  operator  alice  next    01a24609-9d58-7333-a467-2f2a56ec79a5
01a24609-a1fa-7e8d-aea8-c0a8209c7bd4  2026-12-05 11:49  operator  alice  next    01a24609-9d58-7333-a467-2f2a56ec79a5
01a24609-a291-72c6-98fb-f1c239b56de3  2026-12-05 11:49  operator  bob    next    01a24609-9df9-70ed-afb5-9268224aad3a

```

## Part 3: the database

As the superuser, then as the module's own login.

```
$ psql -h 127.0.0.1 -p 55435 -U postgres -d telesales
SELECT c.name AS campaign, l.name, l.status, l.held_by, l.lease_until IS NOT NULL AS leased, l.last_called_at FROM leads l JOIN campaigns c ON c.id = l.campaign_id ORDER BY l.created_at, l.id;
    campaign     |      name       |  status   | held_by | leased |        last_called_at         
-----------------+-----------------+-----------+---------+--------+-------------------------------
 Spring renewals | Ada Byron       | won       |         | f      | 2026-12-05 11:50:44.133277+00
 Spring renewals | Grace Hopper    | contacted | bob     | t      | 2026-12-05 11:49:28.955339+00
 Spring renewals | Alan Turing     | won       |         | f      | 2026-12-05 11:50:44.646059+00
 Autumn upsell   | Edsger Dijkstra | lost      |         | f      | 2026-12-05 11:49:29.395521+00
 Spring renewals | Barbara Liskov  | won       |         | f      | 2026-12-05 11:50:55.47921+00
(5 rows)

SELECT agent, outcome, duration_seconds, notes, created_at FROM calls ORDER BY created_at, id;
 agent |  outcome  | duration_seconds |             notes              |          created_at           
-------+-----------+------------------+--------------------------------+-------------------------------
 alice | callback  |               95 | Busy, call back in a minute    | 2026-12-05 11:49:27.922662+00
 bob   | connected |              240 | Wants a quote                  | 2026-12-05 11:49:28.122396+00
 alice | no-answer |               25 |                                | 2026-12-05 11:49:28.456944+00
 carol | connected |              130 | Send pricing                   | 2026-12-05 11:49:28.955339+00
 carol | lost      |               60 | Not interested                 | 2026-12-05 11:49:29.395521+00
 bob   | won       |              410 | Signed for 12 months           | 2026-12-05 11:50:44.133277+00
 bob   | won       |              180 |                                | 2026-12-05 11:50:44.646059+00
 dave  | won       |              320 | Logged with no host in between | 2026-12-05 11:50:55.47921+00
(8 rows)

SELECT actor, as_agent, action, subject, created_at FROM acting_audit ORDER BY created_at DESC, id DESC LIMIT 5;
  actor   | as_agent |  action  |               subject                |          created_at           
----------+----------+----------+--------------------------------------+-------------------------------
 operator | dave     | log-call | 01a2460a-fb36-7de3-ac4d-ac281ab32f5a | 2026-12-05 11:50:55.47921+00
 operator | dave     | next     | 01a2460a-fb36-7de3-ac4d-ac281ab32f5a | 2026-12-05 11:50:54.818967+00
 operator | alice    | next     |                                      | 2026-12-05 11:50:44.952643+00
 operator | bob      | next     | 01a24609-9df9-70ed-afb5-9268224aad3a | 2026-12-05 11:50:44.811855+00
 operator | bob      | log-call | 01a24609-9eb0-71f4-a9c4-c5f9085ad6f6 | 2026-12-05 11:50:44.646059+00
(5 rows)

SELECT indexname, indexdef FROM pg_indexes WHERE tablename = 'leads' ORDER BY indexname;
     indexname     |                                                                                                   indexdef                                                                                                    
-------------------+---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------
 ix_leads_campaign | CREATE INDEX ix_leads_campaign ON public.leads USING btree (campaign_id, created_at, id)
 ix_leads_held     | CREATE INDEX ix_leads_held ON public.leads USING btree (held_by, lease_until) WHERE (held_by IS NOT NULL)
 ix_leads_list     | CREATE INDEX ix_leads_list ON public.leads USING btree (created_at, id)
 ix_leads_queue    | CREATE INDEX ix_leads_queue ON public.leads USING btree (campaign_id, callback_at, last_called_at NULLS FIRST, created_at, id) WHERE (status = ANY (ARRAY['new'::text, 'contacted'::text, 'callback'::text]))
 leads_pkey        | CREATE UNIQUE INDEX leads_pkey ON public.leads USING btree (id)
(5 rows)

SELECT conname, pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = 'leads'::regclass AND contype = 'c' ORDER BY conname;
       conname       |                                            pg_get_constraintdef                                             
---------------------+-------------------------------------------------------------------------------------------------------------
 callback_has_time   | CHECK (((status = 'callback'::text) = (callback_at IS NOT NULL)))
 leads_company_check | CHECK (((char_length(company) >= 1) AND (char_length(company) <= 100)))
 leads_held_by_check | CHECK (((char_length(held_by) >= 1) AND (char_length(held_by) <= 64)))
 leads_name_check    | CHECK (((char_length(name) >= 1) AND (char_length(name) <= 100)))
 leads_phone_check   | CHECK ((phone ~ '^[0-9+() -]{3,32}$'::text))
 leads_status_check  | CHECK ((status = ANY (ARRAY['new'::text, 'contacted'::text, 'callback'::text, 'won'::text, 'lost'::text])))
 lease_is_whole      | CHECK (((held_by IS NULL) = (lease_until IS NULL)))
(7 rows)

SELECT table_name, string_agg(privilege_type, ', ' ORDER BY privilege_type) AS app_rights FROM information_schema.role_table_grants WHERE grantee = 'telesales_app' GROUP BY table_name ORDER BY table_name;
    table_name     |           app_rights           
-------------------+--------------------------------
 acting_audit      | DELETE, INSERT, SELECT, UPDATE
 calls             | DELETE, INSERT, SELECT, UPDATE
 campaigns         | DELETE, INSERT, SELECT, UPDATE
 leads             | DELETE, INSERT, SELECT, UPDATE
 schema_migrations | SELECT
(5 rows)


$ psql -h 127.0.0.1 -p 55435 -U telesales_app -d telesales   # the module login the host and plat use
ALTER TABLE leads ADD COLUMN sneaky text;
ERROR:  must be owner of table leads
DROP TABLE calls;
ERROR:  must be owner of table calls
CREATE TABLE extra (id int);
ERROR:  permission denied for schema public
LINE 1: CREATE TABLE extra (id int);
                     ^
UPDATE acting_audit SET as_agent = 'someone' WHERE true;
ERROR:  acting_audit is append-only
CONTEXT:  PL/pgSQL function acting_audit_append_only() line 3 at RAISE
DELETE FROM acting_audit WHERE true;
ERROR:  acting_audit is append-only
CONTEXT:  PL/pgSQL function acting_audit_append_only() line 3 at RAISE
INSERT INTO calls (id, lead_id, agent, outcome, duration_seconds, created_at) SELECT gen_random_uuid(), id, 'x', 'ringing', 1, now() FROM leads LIMIT 1;
ERROR:  new row for relation "calls" violates check constraint "calls_outcome_check"
DETAIL:  Failing row contains (27cdb6b8-2874-4540-b33b-a68a0fae569c, 01a24609-9f47-7843-9e48-de5dc7484339, x, ringing, 1, null, null, 2026-12-05 11:51:08.997585+00).
```

## Part 4: native plat

`dotnet publish src/Platform.Cli -c Release -r linux-x64 -o /tmp/plat-telesales` finished with 0 warnings. The resulting 20 MB native `plat` ran `telesales panel` over HTTP and `telesales leads card --agent bob --json` against `postgres://`, with the same answers as the JIT build above.
