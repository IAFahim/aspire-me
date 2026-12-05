# Directory tour

A real run, recorded on 2026-12-05. The host ran in Production against the `pg-directory`
container (Postgres 18.6), started with:

```
ConnectionStrings__platform-server="Host=127.0.0.1;Port=55434" PLATFORM_DB_SECRET=<16+ chars> \
ASPNETCORE_ENVIRONMENT=Production Platform__ApiKey=<operator key> ASPNETCORE_URLS=http://127.0.0.1:5202 \
dotnet run --no-launch-profile --project src/Platform.Host -c Release
```

`plat` is `src/Platform.Cli/bin/Release/net10.0/plat`. Passwords and machine secrets were typed at
the prompts (stdin), so they do not show. The one-time machine secret and the two agent tokens are
replaced below with `<shown once>`; everything else is the output as printed. Exit codes: 0 ok,
3 refused as invalid or conflicting, 4 not allowed.

```text
## 1. Operator builds a small company over HTTP (PLAT_URL=http://127.0.0.1:5202, PLAT_KEY=operator key)

$ plat directory ous add corp -d The company
created OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory ous add corp/sales
created OU=sales,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory ous add corp/sales/eu
created OU=eu,OU=sales,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory ous add corp/it
created OU=it,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory ous list
path           dn                                       description
(domain)       DC=plat,DC=local                         The domain root
corp           OU=corp,DC=plat,DC=local                 The company
corp/sales     OU=sales,OU=corp,DC=plat,DC=local
corp/sales/eu  OU=eu,OU=sales,OU=corp,DC=plat,DC=local
corp/it        OU=it,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory users add alice --name Alice Archer --mail alice@plat.local --ou corp/sales   # password typed at the prompt
password for alice: created CN=alice,OU=sales,OU=corp,DC=plat,DC=local

[exit 0]

$ plat directory users add bob --name Bob Byte --ou corp/it   # password typed at the prompt
password for bob: created CN=bob,OU=it,OU=corp,DC=plat,DC=local

[exit 0]

$ plat directory users add carol --name Carol Côté --ou corp/sales/eu   # password typed at the prompt
password for carol: created CN=carol,OU=eu,OU=sales,OU=corp,DC=plat,DC=local

[exit 0]

$ plat directory users add dave --name Dave Short --ou corp   # password typed at the prompt
password for dave: error: password: A password here is 8 to 256 characters.

[exit 3]

$ plat directory groups add staff --ou corp -d Everyone
created CN=staff,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory groups add sales --ou corp/sales
created CN=sales,OU=sales,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory groups add eu-sales --ou corp/sales/eu
created CN=eu-sales,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory groups add it-admins --ou corp/it
created CN=it-admins,OU=it,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory groups add-member sales alice
alice is now a member of sales
[exit 0]

$ plat directory groups add-member eu-sales carol
carol is now a member of eu-sales
[exit 0]

$ plat directory groups add-member sales eu-sales --group
eu-sales is now a member of sales
[exit 0]

$ plat directory groups add-member staff sales --group
sales is now a member of staff
[exit 0]

$ plat directory groups add-member it-admins bob
bob is now a member of it-admins
[exit 0]

$ plat directory groups add-member staff it-admins --group
it-admins is now a member of staff
[exit 0]

# cycle attempt: staff already holds sales, which holds eu-sales

$ plat directory groups add-member eu-sales staff --group
error: member: That would make a group a member of itself, through the groups it already belongs to.
[exit 3]

$ plat directory groups grant staff pingpong.player
staff now grants pingpong.player
[exit 0]

$ plat directory groups grant sales pingpong.admin
sales now grants pingpong.admin
[exit 0]

$ plat directory groups grant it-admins directory.admin
it-admins now grants directory.admin
[exit 0]

$ plat directory groups show staff
group        staff
dn           CN=staff,OU=corp,DC=plat,DC=local
description  Everyone
roles        pingpong.player
kind   member     dn
group  it-admins  CN=it-admins,OU=it,OU=corp,DC=plat,DC=local
group  sales      CN=sales,OU=sales,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory users show carol
account     carol
name        Carol Côté
mail        
dn          CN=carol,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
state       enabled
member of   eu-sales
all groups  eu-sales, sales, staff
roles       pingpong.admin, pingpong.player
[exit 0]

$ plat directory policies set baseline --min-password-length 10 --screen-lock-minutes 15 --usb-storage deny --apps *
baseline: minPasswordLength=10, screenLockMinutes=15, usbStorage=false, apps=*
[exit 0]

$ plat directory policies link baseline corp
baseline linked to corp
[exit 0]

$ plat directory policies set sales-desk --apps directory --wallpaper https://plat.local/sales.png
sales-desk: wallpaper=https://plat.local/sales.png, apps=directory
[exit 0]

$ plat directory policies link sales-desk corp/sales
sales-desk linked to corp/sales
[exit 0]

$ plat directory policies set it-desk --usb-storage allow --screen-lock-minutes 5
it-desk: screenLockMinutes=5, usbStorage=true
[exit 0]

$ plat directory policies link it-desk corp/it
it-desk linked to corp/it
[exit 0]

$ plat directory policies list
policy      settings                                                              linked to
baseline    minPasswordLength=10, screenLockMinutes=15, usbStorage=false, apps=*  corp
sales-desk  wallpaper=https://plat.local/sales.png, apps=directory                corp/sales
it-desk     screenLockMinutes=5, usbStorage=true                                  corp/it
[exit 0]

$ plat directory policies effective user carol
user carol in corp/sales/eu
setting            value                         from
minPasswordLength  10                            policy baseline at corp
screenLockMinutes  15                            policy baseline at corp
usbStorage         deny                          policy baseline at corp
wallpaper          https://plat.local/sales.png  policy sales-desk at corp/sales
apps               directory                     policy sales-desk at corp/sales
[exit 0]

$ plat directory join PC-042 --ou corp/it --os Windows 11
joined  CN=PC-042,OU=it,OU=corp,DC=plat,DC=local
secret  <shown once>
note    the secret is shown once; only its SHA-256 is stored
[exit 0]
## 2. A PC logs a user on, and the desk shows what each layer allows

$ plat directory logon PC-042 carol   # machine secret and password typed at the prompts; the secret is wrong
machine secret for PC-042: password for carol: error: Logon failed. The computer, its secret, the account or the password is wrong, or the account cannot log on now.

[exit 4]

$ plat directory logon PC-042 carol   # right secret, wrong password
machine secret for PC-042: password for carol: error: Logon failed. The computer, its secret, the account or the password is wrong, or the account cannot log on now.

[exit 4]

$ plat directory logon PC-042 carol   # right secret, right password
machine secret for PC-042: password for carol: logon        carol at PC-042
dn           CN=carol,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
groups       eu-sales, sales, staff
roles        pingpong.admin, pingpong.player
apps         directory
screen lock  5 min
usb storage  allow
wallpaper    https://plat.local/sales.png

[exit 0]

$ plat directory computers show PC-042
computer    PC-042
dn          CN=PC-042,OU=it,OU=corp,DC=plat,DC=local
os          Windows 11
joined      2026-12-05 11:50
last logon  2026-12-05 11:50
by          carol
[exit 0]

$ plat directory desk PC-042 carol
PC-042 / carol
step       allows     leaves               from
installed  *          directory, pingpong  Platform:Modules
computer   *          directory, pingpong  policy baseline at corp
user       directory  directory            policy sales-desk at corp/sales
usable: directory
[exit 0]

$ plat directory desk PC-042 bob
PC-042 / bob
step       allows  leaves               from
installed  *       directory, pingpong  Platform:Modules
computer   *       directory, pingpong  policy baseline at corp
user       *       directory, pingpong  policy baseline at corp
usable: directory, pingpong
[exit 0]

$ plat directory export
version: 1

dn: DC=plat,DC=local
objectClass: top
objectClass: domain
dc: plat
distinguishedName: DC=plat,DC=local

dn: OU=corp,DC=plat,DC=local
objectClass: top
objectClass: organizationalUnit
ou: corp
description: The company
distinguishedName: OU=corp,DC=plat,DC=local

dn: OU=sales,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: organizationalUnit
ou: sales
distinguishedName: OU=sales,OU=corp,DC=plat,DC=local

dn: OU=eu,OU=sales,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: organizationalUnit
ou: eu
distinguishedName: OU=eu,OU=sales,OU=corp,DC=plat,DC=local

dn: OU=it,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: organizationalUnit
ou: it
distinguishedName: OU=it,OU=corp,DC=plat,DC=local

dn: CN=alice,OU=sales,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: person
objectClass: organizationalPerson
objectClass: user
cn: alice
sAMAccountName: alice
displayName: Alice Archer
mail: alice@plat.local
userPrincipalName: alice@plat.local
userAccountControl: 512
memberOf: CN=sales,OU=sales,OU=corp,DC=plat,DC=local
distinguishedName: CN=alice,OU=sales,OU=corp,DC=plat,DC=local

dn: CN=bob,OU=it,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: person
objectClass: organizationalPerson
objectClass: user
cn: bob
sAMAccountName: bob
displayName: Bob Byte
userPrincipalName: bob@plat.local
userAccountControl: 512
memberOf: CN=it-admins,OU=it,OU=corp,DC=plat,DC=local
distinguishedName: CN=bob,OU=it,OU=corp,DC=plat,DC=local

dn: CN=carol,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: person
objectClass: organizationalPerson
objectClass: user
cn: carol
sAMAccountName: carol
displayName:: Q2Fyb2wgQ8O0dMOp
userPrincipalName: carol@plat.local
userAccountControl: 512
memberOf: CN=eu-sales,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
distinguishedName: CN=carol,OU=eu,OU=sales,OU=corp,DC=plat,DC=local

dn: CN=staff,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: group
cn: staff
sAMAccountName: staff
description: Everyone
member: CN=it-admins,OU=it,OU=corp,DC=plat,DC=local
member: CN=sales,OU=sales,OU=corp,DC=plat,DC=local
distinguishedName: CN=staff,OU=corp,DC=plat,DC=local

dn: CN=sales,OU=sales,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: group
cn: sales
sAMAccountName: sales
member: CN=alice,OU=sales,OU=corp,DC=plat,DC=local
member: CN=eu-sales,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
distinguishedName: CN=sales,OU=sales,OU=corp,DC=plat,DC=local

dn: CN=eu-sales,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: group
cn: eu-sales
sAMAccountName: eu-sales
member: CN=carol,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
distinguishedName: CN=eu-sales,OU=eu,OU=sales,OU=corp,DC=plat,DC=local

dn: CN=it-admins,OU=it,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: group
cn: it-admins
sAMAccountName: it-admins
member: CN=bob,OU=it,OU=corp,DC=plat,DC=local
distinguishedName: CN=it-admins,OU=it,OU=corp,DC=plat,DC=local

dn: CN=PC-042,OU=it,OU=corp,DC=plat,DC=local
objectClass: top
objectClass: person
objectClass: organizationalPerson
objectClass: user
objectClass: computer
cn: PC-042
sAMAccountName: PC-042$
operatingSystem: Windows 11
dNSHostName: pc-042.plat.local
distinguishedName: CN=PC-042,OU=it,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory audit -n 12
at                actor     action         subject                       ok
2026-12-05 11:50  carol     logon          carol @ PC-042                yes
2026-12-05 11:50  carol     logon          carol @ PC-042                NO
2026-12-05 11:50  carol     logon          carol @ PC-042                NO
2026-12-05 11:50  operator  computer.join  PC-042                        yes
2026-12-05 11:50  operator  policy.link    it-desk @ corp/it             yes
2026-12-05 11:50  operator  policy.put     it-desk                       yes
2026-12-05 11:50  operator  policy.link    sales-desk @ corp/sales       yes
2026-12-05 11:50  operator  policy.put     sales-desk                    yes
2026-12-05 11:50  operator  policy.link    baseline @ corp               yes
2026-12-05 11:50  operator  policy.put     baseline                      yes
2026-12-05 11:50  operator  role.grant     directory.admin -> it-admins  yes
2026-12-05 11:50  operator  role.grant     pingpong.admin -> sales       yes
[exit 0]

## 3. Users sign in (no operator key); the platform hides modules outside their apps

$ plat login carol   # wrong password
password for carol: error: Sign-in failed. The key, account or password is wrong, or the account cannot sign in.

[exit 4]

$ plat login carol   # password typed at the prompt
password for carol: signed in as carol

[exit 0]

$ plat status
platform     http://127.0.0.1:5202/
you          carol [pingpong.admin, pingpong.player]
environment  Production

  ● directory
  ○ pingpong   Not in your apps. (policy sales-desk at corp/sales)
[exit 0]

$ plat directory users list
account  name          ou             state
alice    Alice Archer  corp/sales     enabled
bob      Bob Byte      corp/it        enabled
carol    Carol Côté    corp/sales/eu  enabled
[exit 0]

$ plat directory groups add hackers
error: This needs the role directory.admin.
[exit 4]

$ plat token new carol-agent
account  carol
label    carol-agent
expires  2027-01-04 11:50
token    <shown once>
[exit 0]

$ plat login bob   # password typed at the prompt
password for bob: signed in as bob

[exit 0]

$ plat status
platform     http://127.0.0.1:5202/
you          bob [directory.admin, pingpong.player]
environment  Production

  ● pingpong
  ● directory
[exit 0]

$ plat token new bob-agent
account  bob
label    bob-agent
expires  2027-01-04 11:50
token    <shown once>
[exit 0]

$ PLAT_TOKEN=<carol-agent token> plat mcp   # initialize, tools/list, directory_desk, directory_audit (output through jq)
{"id":1,"server":"plat"}
{"id":2,"tools":["pingpong_ping","pingpong_rally","pingpong_player","pingpong_leaderboard","pingpong_remove","directory_ous","directory_users","directory_user","directory_groups","directory_group","directory_computers","directory_policies","directory_effective","directory_desk"]}
{"id":3,"usable":["directory"],"surface":"a2ui://directory/desk"}
{"id":4,"isError":true,"text":"This needs the role directory.admin."}

$ PLAT_TOKEN=<bob-agent token> plat mcp   # bob is in it-admins, which grants directory.admin
{"id":1,"server":"plat"}
{"id":2,"tools":["pingpong_ping","pingpong_rally","pingpong_player","pingpong_leaderboard","directory_ous","directory_users","directory_user","directory_groups","directory_group","directory_computers","directory_policies","directory_effective","directory_desk","directory_audit"]}
{"id":4,"isError":null,"text":"{\"entries\":[{\"id\":\"01a2460a-54b2-741a-b495-9534b0b3068d\",\"at\":\"2026-12-05T11:50:11.890875\\u002B00:00\",\"actor\":\"bob\",\"action\":\"token.issue\",\"subject\":\"bob-agent\""}
{"id":3,"usable":["directory"],"surface":"a2ui://directory/desk"}

## 4. A membership change counts on the next request

$ plat login carol   # password typed at the prompt
password for carol: signed in as carol

[exit 0]

$ plat status
platform     http://127.0.0.1:5202/
you          carol [pingpong.admin, pingpong.player]
environment  Production

  ● directory
  ○ pingpong   Not in your apps. (policy sales-desk at corp/sales)
[exit 0]

$ PLAT_KEY=<operator> plat directory groups remove-member eu-sales carol
carol left eu-sales
[exit 0]

$ plat status
platform     http://127.0.0.1:5202/
you          carol []
environment  Production

  ● directory
  ○ pingpong   Not in your apps. (policy sales-desk at corp/sales)
[exit 0]

$ PLAT_KEY=<operator> plat directory groups add-member eu-sales carol
carol is now a member of eu-sales
[exit 0]

$ plat status
platform     http://127.0.0.1:5202/
you          carol [pingpong.admin, pingpong.player]
environment  Production

  ● directory
  ○ pingpong   Not in your apps. (policy sales-desk at corp/sales)
[exit 0]

$ PLAT_KEY=<operator> plat directory audit -n 8
at                actor     action               subject                 ok
2026-12-05 11:50  operator  group.member.add     eu-sales += user carol  yes
2026-12-05 11:50  operator  group.member.remove  eu-sales -= user carol  yes
2026-12-05 11:50  carol     sign-in              carol                   yes
2026-12-05 11:50  bob       token.issue          bob-agent               yes
2026-12-05 11:50  bob       sign-in              bob                     yes
2026-12-05 11:50  carol     token.issue          carol-agent             yes
2026-12-05 11:50  carol     sign-in              carol                   yes
2026-12-05 11:50  carol     sign-in              carol                   NO
[exit 0]

## 5. The same reads with no host: PLAT_URL=postgres://127.0.0.1:55434 (local binding, as operator)

$ plat status
platform  postgres://127.0.0.1:55434/
binding   local: every module runs inside plat, as operator
[exit 0]

$ plat directory users list
account  name          ou             state
alice    Alice Archer  corp/sales     enabled
bob      Bob Byte      corp/it        enabled
carol    Carol Côté    corp/sales/eu  enabled
[exit 0]

$ plat directory groups show sales
group        sales
dn           CN=sales,OU=sales,OU=corp,DC=plat,DC=local
description  
roles        pingpong.admin
kind   member    dn
user   alice     CN=alice,OU=sales,OU=corp,DC=plat,DC=local
group  eu-sales  CN=eu-sales,OU=eu,OU=sales,OU=corp,DC=plat,DC=local
[exit 0]

$ plat directory desk PC-042 carol
PC-042 / carol
step       allows     leaves               from
installed  *          directory, pingpong  Platform:Modules
computer   *          directory, pingpong  policy baseline at corp
user       directory  directory            policy sales-desk at corp/sales
usable: directory
[exit 0]

$ plat directory policies effective computer PC-042
computer PC-042 in corp/it
setting            value      from
minPasswordLength  10         policy baseline at corp
screenLockMinutes  5          policy it-desk at corp/it
usbStorage         allow      policy it-desk at corp/it
wallpaper          (not set)
apps               *          policy baseline at corp
[exit 0]

$ plat directory computers list
computer  os          ou       last logon        by
PC-042    Windows 11  corp/it  2026-12-05 11:50  carol
[exit 0]
## 6. What Postgres holds (psql as the postgres superuser in the pg-directory container)

$ psql -d directory -c "SELECT account, ou, enabled, failures, locked_until, password_iterations, length(password_salt) AS salt_bytes, length(password_hash) AS hash_bytes FROM users ORDER BY account"
 account |      ou       | enabled | failures | locked_until | password_iterations | salt_bytes | hash_bytes 
---------+---------------+---------+----------+--------------+---------------------+------------+------------
 alice   | corp/sales    | t       |        0 |              |              600000 |         16 |         32
 bob     | corp/it       | t       |        0 |              |              600000 |         16 |         32
 carol   | corp/sales/eu | t       |        0 |              |              600000 |         16 |         32
(3 rows)


$ psql -d directory -c "SELECT g.name AS grp, coalesce(u.account, mg.name) AS member FROM memberships m JOIN groups g ON g.id = m.group_id LEFT JOIN users u ON u.id = m.member_user LEFT JOIN groups mg ON mg.id = m.member_group ORDER BY 1, 2"
    grp    |  member   
-----------+-----------
 eu-sales  | carol
 it-admins | bob
 sales     | alice
 sales     | eu-sales
 staff     | it-admins
 staff     | sales
(6 rows)


$ psql -d directory -c "SELECT name, length(secret_digest) AS digest_hex_chars, last_logon IS NOT NULL AS logged_on, last_user FROM computers"
  name  | digest_hex_chars | logged_on | last_user 
--------+------------------+-----------+-----------
 PC-042 |               64 | t         | carol
(1 row)


$ psql -d directory -c "SELECT label, account, length(digest) AS digest_hex_chars, expires_at > now() AS live FROM agent_tokens ORDER BY label"
    label    | account | digest_hex_chars | live 
-------------+---------+------------------+------
 bob-agent   | bob     |               64 | t
 carol-agent | carol   |               64 | t
(2 rows)


$ psql -d directory -c "SELECT grantee, table_schema, table_name, string_agg(privilege_type, ', ' ORDER BY privilege_type) FROM information_schema.role_table_grants WHERE grantee = 'directory_app' AND table_schema = 'audit' GROUP BY 1, 2, 3"
    grantee    | table_schema | table_name |   string_agg   
---------------+--------------+------------+----------------
 directory_app | audit        | events     | INSERT, SELECT
(1 row)


$ psql -d directory -c "SELECT action, ok, count(*) FROM audit.events GROUP BY 1, 2 ORDER BY 1, 2"
       action        | ok | count 
---------------------+----+-------
 computer.join       | t  |     1
 group.create        | t  |     4
 group.member.add    | t  |     7
 group.member.remove | t  |     1
 logon               | f  |     2
 logon               | t  |     1
 ou.create           | t  |     4
 policy.link         | t  |     3
 policy.put          | t  |     3
 role.grant          | t  |     3
 sign-in             | f  |     1
 sign-in             | t  |     3
 token.issue         | t  |     2
 user.create         | t  |     3
(14 rows)


$ psql -d directory -c "SET ROLE directory_app; DELETE FROM audit.events"
ERROR:  permission denied for table events
SET

$ psql -d directory -c "SET ROLE directory_app; UPDATE audit.events SET ok = true WHERE NOT ok"
SET
ERROR:  permission denied for table events

$ psql -d directory -c "SET ROLE directory_app; ALTER TABLE users ADD COLUMN sneaky int"
SET
ERROR:  must be owner of table users
```
