#!/usr/bin/env bash
# The scenarios' test people and settings, for every story's scenarios in this project: set up and removed through the API of the host the scenarios
# run against. One script, run by build-agent before a host run (create), just before the run (token) and after it (remove).
#   people.sh create   creates the roles and users listed under PEOPLE below, each in its tenant (see TENANTS), signs each user in, checks that
#                      the sign-in lands in that tenant, and writes a bearer token to a file; checks that the server states DescriptionLanguage
#                      (it chooses none) and notes what it states for DescriptionSearchReach. A second run changes no role, user or setting: it
#                      creates what is missing, sets a role's permissions only where they differ, and signs the people in again.
#   people.sh token    signs the people in again and rewrites the token files (an access token expires).
#   people.sh remove   puts DescriptionSearchReach back to what the server stated at the first create, deletes the users and then the roles that
#                      create made (and no other), and removes the files this script wrote. A second run changes nothing.
# Environment; none has a default, and a missing one stops the script naming it:
#   FDW_SCENARIO_HOST           base address of the host, the same value the scenarios use
#   FDW_SCENARIO_CONFIRM        must equal FDW_SCENARIO_HOST: the host you mean, typed twice, so the wrong host is not acted on by accident
#   FDW_SCENARIO_PEOPLE_DIR     a directory OUTSIDE any git work tree, mode 700, where the files go (mode 600)
#   FDW_ADMIN_TOKEN_FILE        (create, remove) a file holding a bearer token of an administrator who acts in the GLOBAL tenant, may switch into
#                               the two tenants below and there create and delete users and roles; supplied by the host owner, never created here
#   FDW_SCENARIO_TENANT         (create, remove) the slug of the tenant the scenario people act in (its id is looked up: ids change when a
#                               database is rebuilt, slugs do not)
#   FDW_SCENARIO_OTHER_TENANT   (create, remove) the slug of a second tenant, for the people of another tenant
# TENANTS: the settings person acts in the administrator's own tenant, because a server setting row is written under the tenant its writer acts
# in and only a row of the global (or default) tenant is read by every tenant. The other-tenant people act in FDW_SCENARIO_OTHER_TENANT, everyone
# else in FDW_SCENARIO_TENANT. Neither may be the global or the default tenant: their rows are read by every tenant, so the scenarios that a
# person of another tenant does not find a thing would fail. The three tenants must differ, and the script stops if they do not.
# A new user's first password is always marked must-change, so create changes it at once through POST /auth/password (the anonymous route
# for a password that must be changed) and keeps only the new one. first-<person> holds the first password until that change is done.
# Files in FDW_SCENARIO_PEOPLE_DIR: token-<person>, password-<person>, first-<person>, made (the host and each role and user create made there, with its tenant),
# reach-before (the DescriptionSearchReach record as found: "none", "on:<value>" or "off:<value>"; a server setting cannot be deleted, so remove puts back that
# record, value and active flag). No token, password or key is printed, passed as a command-line argument (curl gets a token as a header file and each body as a
# file) or written anywhere but the mode-600 files above and temporary files of the same mode that are removed on exit. The passwords are random,
# kept only so `token` can sign in again, and removed by `remove`. Dev only: it acts on the host you name and on no other.
# A role or user of these names that exists on the host and that this directory did not create stops `create`: it is not changed and `remove`
# does not delete it.
set -u
umask 077
ACTION=${1:?create, token or remove}
case $ACTION in create|token|remove) ;; *) echo "STOP: create, token or remove." >&2; exit 2 ;; esac
need() { local n=$1; [ -n "${!n:-}" ] || { echo "STOP: $n is not set; nothing stands in for it." >&2; exit 2; }; }
need FDW_SCENARIO_HOST; need FDW_SCENARIO_CONFIRM; need FDW_SCENARIO_PEOPLE_DIR
[ "$FDW_SCENARIO_CONFIRM" = "$FDW_SCENARIO_HOST" ] || { echo "STOP: FDW_SCENARIO_CONFIRM is not the same as FDW_SCENARIO_HOST." >&2; exit 2; }
D=$FDW_SCENARIO_PEOPLE_DIR
[ -d "$D" ] || { echo "STOP: $D is not a directory." >&2; exit 2; }
[ "$(stat -c %a "$D")" = 700 ] || { echo "STOP: $D must be mode 700." >&2; exit 2; }
git -C "$D" rev-parse --is-inside-work-tree >/dev/null 2>&1 && { echo "STOP: $D is inside a git work tree." >&2; exit 2; }
API=${FDW_SCENARIO_HOST%/}/api/v1
MADE=$D/made
[ ! -e "$MADE" ] || [ "$(head -n 1 "$MADE")" = "host $API" ] || { echo "STOP: $MADE records what was made on another host ($(head -n 1 "$MADE")); remove it there first." >&2; exit 2; }
TMPS=()
cleanup() { [ ${#TMPS[@]} -gt 0 ] && rm -f "${TMPS[@]}"; }
trap cleanup EXIT
mk() { MK=$(mktemp) || exit 3; TMPS+=("$MK"); }  # sets MK; not called in $(...), a subshell would lose the TMPS entry

# PEOPLE: <person> is the token file's name; the scenarios read FDW_SCENARIO_TOKEN_<PERSON> (upper case, - as _). A story that needs another person
# or permission adds it here and says so in its README section.
PEOPLE=(read write containers none settings lists configuration promotion console secrets tenant-admin other-tenant other-tenant-lists evaluations-read glossary glossary-global operator viewer datareader maintenance maintenance-global pipeline-manager pipeline-writer pipelines-read)
# A username is letters, digits and underscores, starting with a letter (CreateUserRequestValidator); a role name may hold hyphens.
user_of() { echo "scenario_${1//-/_}"; }
place_of() { case $1 in settings|secrets|glossary-global|maintenance-global) echo admin;; other-tenant*) echo other;; *) echo home;; esac; }
role_of() { case $1 in none|secrets|tenant-admin|operator|viewer|datareader) echo "";; *) echo "scenario-$1-role";; esac; }
# seeded_of person: the seeded roles a person holds beside its own. secrets (FDW-8147): the secret manager list asks the platform administrator's policy
# (system:admin), which no permission grants: the Admin role, held in the global tenant, answers it (PermissionClaimsPreProcessor). The same person makes and
# searches the identities (FDW-9223): only a platform administrator states the secret an identity reads. tenant-admin (FDW-9246): the Admin role held in the
# scenarios' own tenant, which is not the global one, so not a platform administrator: refused the secret manager routes.
# maintenance, maintenance-global (FDW-10373): the seeded DataEngineer role, which the ETL gateway requires of a run that maintains a data store, beside a role of their own.
# operator, viewer and datareader (FDW-9867): the seeded Operator, Viewer and DataReader roles as they stand, in the scenarios' own tenant, for what each may do with evaluations.
seeded_of() { case $1 in secrets|tenant-admin) echo "Admin";; operator) echo "Operator";; viewer) echo "Viewer";; datareader) echo "DataReader";; maintenance|maintenance-global) echo "DataEngineer";; *) echo "";; esac; }
perms_of() {
  case $1 in
    read)       echo "datastores:read" ;;                                              # FDW-5663
    write)      echo "datastores:read datastores:write datastores:delete"              # FDW-5663; it lists rows as the writer
                echo "connections:read datasets:read datasets:write datasets:delete"   # FDW-8007, FDW-8143
                echo "datastore-containers:read data-views:read data-views:write data-views:delete tags:read tags:write tags:delete" ;; # FDW-8144
    containers) echo "datastore-containers:read" ;;                                    # FDW-8144: not datastores:read
    settings)   echo "settings/server:read settings/server:write" ;;                   # FDW-8143, FDW-8145
    lists)      echo "pipelines:read pipelines:write pipelines:delete scripts:read scripts:write scripts:delete" # FDW-8145
                echo "webhooks:read webhooks:write webhooks:delete calculation-entities:read calculation-entities:write calculation-entities:delete"
                echo "notifications:read notifications:write notifications:delete notifications/rules:read notifications/rules:write"
                echo "settings/role:read settings/role:write settings/role:delete identities:read identities:write tags:read tags:write"
                echo "organizations:read"                                                # FDW-8145: reads the id of FDW_SCENARIO_ORGANIZATION, the orgId of a new pipeline
                echo "schedules:read notifications/lists:read settings/server:read configurations:read quality/rules:read" # FDW-8147: the lists that read every row
                echo "datastores:read categories:read evaluations:read" ;;               # FDW-8147: annotations, categories; the policies (evaluations:read, FDW-9493)
    configuration) echo "connections:read connections:write connections:delete evaluations:read evaluations:write" # FDW-8146
                   echo "datasets:read datasets:write datasets:delete workspaces:read workspaces:write workspaces:delete"
                   echo "tags:read tags:write tags:delete" ;;                       # FDW-8294: links the fixture tag to its connections
    promotion)     echo "workspaces:read workspaces:write workspaces:delete"                   # FDW-9165: makes two workspaces, promotes between them, reads what moved
                   echo "datastores:read datastores:write datastores:delete connections:read"
                   echo "datasets:read datasets:write datasets:delete"
                   echo "data-views:read data-views:write data-views:delete calculation-entities:read calculation-entities:write calculation-entities:delete" ;; # FDW-9475: a view and a calculation it states a workspace for
    console)       echo "pipelines:read pipelines:hold pipelines:offer pipelines:answer users:read settings/role:read" # 1.7.0 console screens (RUI-1487, RUI-1488)
                   echo "categories:read configurations:read messages:read quality/rules:read evaluations:read schedules:read workspaces:read" # the Studio's entry reads
                   echo "datasets:read datasets:write datastores:read connections:read" ;;   # the data set editors (fields, keys, sources) on AfcPlayers
    other-tenant)       echo "datasets:read datastores:read datastore-containers:read data-views:read" # FDW-8143, FDW-8144
                        echo "connections:read evaluations:read" ;;                    # FDW-8146
    evaluations-read)   echo "evaluations:read" ;;
    pipeline-manager)   echo "pipelines:read pipelines:write workspaces:write" ;;       # FDW-11040: changes what it holds no run role of
    pipeline-writer)    echo "pipelines:read pipelines:write" ;;                        # FDW-11040: manages no workspace
    pipelines-read)     echo "pipelines:read" ;;                                       # FDW-11119: reads a run and writes nothing
    glossary)           echo "categories:read categories:write categories:delete" ;;     # FDW-9615: the scenarios' tenant's own Glossary category
    glossary-global)    echo "categories:read categories:write categories:delete"        # FDW-9615: a shared category, and new terms filed as the global tenant
                        echo "datastores:read datastores:write" ;;                                     # FDW-9589: the ETL scenarios' same-tenant reader, refused PUT /evaluations/{Id}/enabled
    maintenance|maintenance-global) echo "pipelines:read pipelines:write pipelines:delete pipelines:execute scripts:read scripts:write"   # FDW-10373: a maintenance pipeline and its schedule
                        echo "schedules:read schedules:write schedules:delete datastores:read datastores:write connections:read connections:write organizations:read" ;;
    other-tenant-lists) echo "pipelines:read scripts:read webhooks:read calculation-entities:read"        # FDW-8145
                        echo "notifications:read notifications/rules:read settings/role:read identities:read"
                        echo "schedules:read tags:read notifications/lists:read organizations:read quality/rules:read datastores:read evaluations:read" ;; # FDW-8147
  esac
}
json_list() { python3 -I -c 'import json,sys;print(json.dumps(sys.argv[1:]))' "$@"; }

# call HEADERFILE METHOD PATH [JSON]: prints "<method> <path> -> <status>"; sets LASTCODE and BODY (the answer file's path).
call() {
  local h=$1 m=$2 p=$3 b=${4:-}; mk; BODY=$MK
  if [ -n "$b" ]; then mk; local req=$MK; printf '%s' "$b" > "$req"   # the body of POST /users holds a password: a file, never -d
    LASTCODE=$(curl -s -o "$BODY" -w '%{http_code}' -X "$m" "$API$p" -H @"$h" -H 'Content-Type: application/json' --data-binary @"$req")
  else LASTCODE=$(curl -s -o "$BODY" -w '%{http_code}' -X "$m" "$API$p" -H @"$h"); fi
  echo "$m $p -> $LASTCODE"
}
refused() { echo "STOP: $1 answered $LASTCODE:"; head -c 600 "$BODY" | sed -E 's/"(password|initialPassword|accessToken)"[^,}]*/"\1":"..."/g'; echo; exit 3; }
recorded() { [ -e "$MADE" ] && grep -qxF "$1" "$MADE"; }
record() { [ -e "$MADE" ] || printf 'host %s\n' "$API" > "$MADE"; recorded "$1" || printf '%s\n' "$1" >> "$MADE"; }
forget() { mk; grep -vxF "$1" "$MADE" > "$MK"; cat "$MK" > "$MADE"; }
# header FILE: sets MK to a mode-600 curl header file holding the bearer token of FILE.
header() { local f=$1; mk; printf 'Authorization: Bearer %s\n' "$(tr -d '\r\n' < "$f")" > "$MK"; }
# tenant_now HEADERFILE: sets NOW to the id of the tenant the token acts in, read from its tenantId claim (TenantIdClaim). Read from the token, not
# from GET /tenants/current, which asks tenants:read: the scenario people do not hold it.
tenant_now() {
  NOW=$(python3 -I - "$1" <<'PY'
import base64,json,sys
token=open(sys.argv[1]).read().split("Bearer ",1)[1].strip()
part=token.split(".")[1]
print(json.loads(base64.urlsafe_b64decode(part+"="*(-len(part)%4)))["tenantId"].lower())
PY
) || { echo "STOP: a token holds no tenantId claim." >&2; exit 3; }
}
# tenant_id HEADERFILE SLUG: sets ID to the id of the one current tenant with that slug.
tenant_id() {
  call "$1" GET /tenants; [ "$LASTCODE" = 200 ] || refused "listing the tenants"
  ID=$(python3 -I - "$BODY" "$2" <<'PY'
import json,sys
found=[t["id"].lower() for t in json.load(open(sys.argv[1])) if t["slug"]==sys.argv[2] and not t.get("isDeleted")]
if len(found)!=1: sys.exit(3)
print(found[0])
PY
) || { echo "STOP: the host has no single current tenant with the slug '$2'." >&2; exit 2; }
}
# admins: sets TENANT_admin/home/other (ids) and HDR_<id> (an administrator header file acting in that tenant) for the three tenants.
declare -A HDR
admins() {
  need FDW_ADMIN_TOKEN_FILE; need FDW_SCENARIO_TENANT; need FDW_SCENARIO_OTHER_TENANT
  [ -r "$FDW_ADMIN_TOKEN_FILE" ] && [ -s "$FDW_ADMIN_TOKEN_FILE" ] || { echo "STOP: $FDW_ADMIN_TOKEN_FILE is not readable or is empty." >&2; exit 2; }
  header "$FDW_ADMIN_TOKEN_FILE"; local h=$MK
  tenant_id "$h" "$FDW_SCENARIO_TENANT"; TENANT_home=$ID
  tenant_id "$h" "$FDW_SCENARIO_OTHER_TENANT"; TENANT_other=$ID
  tenant_now "$h"; TENANT_admin=$NOW; HDR[$NOW]=$h
  [ "$TENANT_home" != "$TENANT_other" ] && [ "$TENANT_home" != "$TENANT_admin" ] && [ "$TENANT_other" != "$TENANT_admin" ] \
    || { echo "STOP: the administrator's tenant, FDW_SCENARIO_TENANT and FDW_SCENARIO_OTHER_TENANT must be three different tenants." >&2; exit 2; }
  local t; for t in "$TENANT_home" "$TENANT_other"; do
    call "$h" POST /tenants/switch "{\"tenantId\":\"$t\"}"; [ "$LASTCODE" = 200 ] || refused "switching the administrator into the tenant $t"
    mk; local th=$MK
    python3 -I - "$BODY" "$th" <<'PY' || { echo "STOP: switching into the tenant $t answered no token." >&2; exit 3; }
import json,sys
t=json.load(open(sys.argv[1])).get("accessToken") or ""
if not t: sys.exit(3)
open(sys.argv[2],"w").write("Authorization: Bearer %s\n" % t)
PY
    tenant_now "$th"; [ "$NOW" = "$t" ] || { echo "STOP: after switching into $t the administrator acts in $NOW." >&2; exit 3; }
    HDR[$t]=$th
  done
}
tenant_of() { local v=TENANT_$(place_of "$1"); echo "${!v}"; }
# first_change person: replaces the user's first password (first-<person>) by a new one (password-<person>) through POST /auth/password.
first_change() {
  local u req; u=$(user_of "$1"); mk; req=$MK
  [ -e "$D/password-$1" ] || python3 -I -c "import secrets;print(secrets.token_urlsafe(24))" > "$D/password-$1"
  python3 -I - "$u" "$D/first-$1" "$D/password-$1" > "$req" <<'PY'
import json,sys
print(json.dumps({"username":sys.argv[1],"currentPassword":open(sys.argv[2]).read().strip(),"newPassword":open(sys.argv[3]).read().strip()}))
PY
  mk; BODY=$MK
  LASTCODE=$(curl -s -o "$BODY" -w '%{http_code}' -X POST "$API/auth/password" -H 'Content-Type: application/json' --data-binary @"$req"); rm -f "$req"
  echo "POST /auth/password ($u) -> $LASTCODE"
  [ "$LASTCODE" = 204 ] || [ "$LASTCODE" = 200 ] || { echo "STOP: changing the first password of $u answered $LASTCODE. If an earlier run changed it already, run remove, then create."; exit 3; }
  rm -f "$D/first-$1"
}
signin() { # person [tenant id]: signs in, writes token-<person>; with a tenant id, checks that the sign-in acts in it
  local u req out; u=$(user_of "$1"); mk; req=$MK; mk; out=$MK
  [ -r "$D/password-$1" ] || { echo "STOP: $D/password-$1 is not there; run create." >&2; exit 3; }
  python3 -I - "$u" "$D/password-$1" > "$req" <<'PY'
import json,sys
print(json.dumps({"username":sys.argv[1],"password":open(sys.argv[2]).read().strip(),"flowName":"PasswordLogin"}))
PY
  local code; code=$(curl -s -o "$out" -w '%{http_code}' -X POST "$API/auth/login" -H 'Content-Type: application/json' --data-binary @"$req"); rm -f "$req"
  python3 -I - "$out" "$D/token-$1" <<'PY'
import json,sys
try: t=json.load(open(sys.argv[1])).get("accessToken","")
except Exception: t=""
if not t: sys.exit(3)
open(sys.argv[2],"w").write(t)
PY
  local rc=$?; rm -f "$out"
  [ $rc -eq 0 ] || { echo "STOP: sign-in of $u failed (HTTP $code). A user keeps the password it was created with: run remove, then create."; exit 3; }
  chmod 600 "$D/token-$1"; echo "signed in $u (HTTP $code), token written"
  if [ -n "${2:-}" ]; then
    header "$D/token-$1"; tenant_now "$MK"
    [ "$NOW" = "$2" ] || { echo "STOP: $u acts in the tenant $NOW, not $2."; exit 3; }
  fi
}
# setting NAME HEADERFILE: sets STATED to what the server states for the setting: its value when the setting is there and active, else empty.
setting() {
  call "$2" GET "/settings/server/$1"; STATED=""
  [ "$LASTCODE" = 404 ] && return 0
  [ "$LASTCODE" = 200 ] || refused "reading the setting $1"
  STATED=$(python3 -I -c 'import json,sys;a=json.load(open(sys.argv[1]));print((a["settingValue"] or "") if a["isActive"] else "")' "$BODY") \
    || { echo "STOP: the answer for the setting $1 holds no settingValue or isActive." >&2; exit 3; }
}

# record NAME HEADERFILE: sets RECORD to the server setting as the host holds it: "none" when there is no record, else "on:<value>" or "off:<value>" for an
# active or a switched-off record. A record cannot be deleted, so the cleanup puts back this and nothing else.
record_of() {
  call "$2" GET "/settings/server/$1"; RECORD=none
  [ "$LASTCODE" = 404 ] && return 0
  [ "$LASTCODE" = 200 ] || refused "reading the setting $1"
  RECORD=$(python3 -I -c 'import json,sys;a=json.load(open(sys.argv[1]));print(("on:" if a["isActive"] else "off:")+(a["settingValue"] or ""))' "$BODY") \
    || { echo "STOP: the answer for the setting $1 holds no settingValue or isActive." >&2; exit 3; }
}

case $ACTION in
create)
  admins
  for p in "${PEOPLE[@]}"; do
    r=$(role_of "$p"); [ -n "$r" ] || continue
    t=$(tenant_of "$p"); h=${HDR[$t]}
    call "$h" POST /roles "{\"name\":\"$r\",\"displayName\":\"$r\",\"description\":\"Reqnroll scenario fixture\",\"isTenantScoped\":true}"
    case $LASTCODE in
      200|201) record "role $t $r" ;;
      409) recorded "role $t $r" || { echo "STOP: the role $r exists on this host and $D did not create it. It is not changed."; exit 3; } ;;
      *) refused "creating the role $r" ;;
    esac
    # shellcheck disable=SC2046
    wanted=$(json_list $(perms_of "$p"))
    call "$h" GET "/roles/$r/permissions"; [ "$LASTCODE" = 200 ] || refused "reading the permissions of $r"
    # A name may come back with the organization's prefix: the last two parts are the permission.
    python3 -I - "$BODY" "$wanted" <<'PY'
import json,sys
held={":".join(x["name"].split(":")[-2:]) for x in json.load(open(sys.argv[1]))}
sys.exit(0 if held==set(json.loads(sys.argv[2])) else 1)
PY
    case $? in
      0) ;;
      *) # The body property is "permissions" (SetRolePermissionsRequest); a body without it leaves the role untouched and still answers 200.
         call "$h" PATCH "/roles/$r/permissions" "{\"permissions\":$wanted}"
         [ "$LASTCODE" = 200 ] || refused "setting the permissions of $r"
         python3 -I - "$BODY" "$wanted" <<'PY' || { echo "STOP: the permissions of $r are not the ones asked for after the change."; exit 3; }
import json,sys
held={":".join(x["name"].split(":")[-2:]) for x in json.load(open(sys.argv[1]))}
sys.exit(0 if held==set(json.loads(sys.argv[2])) else 1)
PY
         ;;
    esac
  done
  for p in "${PEOPLE[@]}"; do
    u=$(user_of "$p"); t=$(tenant_of "$p")
    if ! recorded "user $t $u"; then
      [ -e "$D/first-$p" ] || python3 -I -c "import secrets;print(secrets.token_urlsafe(24))" > "$D/first-$p"
      body=$(python3 -I - "$u" "$D/first-$p" "$(role_of "$p")" "$(seeded_of "$p")" <<'PY'
import json,sys
u,pw,role,seeded=sys.argv[1],open(sys.argv[2]).read().strip(),sys.argv[3],sys.argv[4].split()
d={"username":u,"signInMethods":{"password":{"initialPassword":pw}}}
# PasswordSignIn (seeded, a platform role) gives signin:password, which the password flows require: without it a correct password is refused (403).
d["roles"]=([role] if role else [])+seeded+["PasswordSignIn"]
print(json.dumps(d))
PY
)
      call "${HDR[$t]}" POST /users "$body"
      case $LASTCODE in
        200|201) record "user $t $u" ;;
        409) echo "STOP: creating $u was refused (a user of that name exists that $D did not create, or its role refuses a password):"; refused "creating the user $u" ;;
        *) # A creation that failed after the account was written answers its id: the account is this run's, so remove deletes it.
           grep -q '"userId"' "$BODY" && record "user $t $u"
           refused "creating the user $u" ;;
      esac
    fi
    [ ! -e "$D/first-$p" ] || first_change "$p"
    signin "$p" "$t"
  done
  header "$D/token-settings"; hs=$MK
  setting DescriptionLanguage "$hs"
  [ -n "$STATED" ] || { echo "STOP: the server states no DescriptionLanguage, which the description scenarios need. This script chooses none."; exit 3; }
  echo "the server states DescriptionLanguage=$STATED"
  record_of DescriptionSearchReach "$hs"
  # A host that held no record ends with its record at the value the run owner states the host registers: nothing stands in for it.
  if [ "$RECORD" = none ] && [ -z "${FDW_SCENARIO_DECLARED_REACH:-}" ]; then
    echo "STOP: the host holds no record of DescriptionSearchReach, so the cleanup needs the environment variable FDW_SCENARIO_DECLARED_REACH (the value the host registers for it). It is not set. Nothing stands in for it. The people are made; set it and run create again." >&2; exit 3
  fi
  [ -e "$D/reach-before" ] || printf '%s' "$RECORD" > "$D/reach-before"
  case $RECORD in none) echo "the server holds no record of DescriptionSearchReach";; on:*) echo "the server holds DescriptionSearchReach, active, ${RECORD#on:}";; *) echo "the server holds DescriptionSearchReach, switched off, ${RECORD#off:}";; esac
  echo "Set these from the token files, without printing them:"
  for p in "${PEOPLE[@]}"; do v=${p^^}; echo "  FDW_SCENARIO_TOKEN_${v//-/_} <- $D/token-$p"; done
  echo "  FDW_SCENARIO_RUN_ROLE=$(role_of lists)"
  ;;
token) for p in "${PEOPLE[@]}"; do signin "$p"; done ;;
remove)
  admins
  if [ -e "$D/reach-before" ]; then
    before=$(cat "$D/reach-before")
    ( signin settings ) || { echo "STOP: DescriptionSearchReach was not put back, so nothing is removed. If the host's database was rebuilt after create, delete $D/reach-before and run remove again."; exit 3; }
    header "$D/token-settings"; hs=$MK
    record_of DescriptionSearchReach "$hs"
    # Put back the record as create found it, value and active flag, exactly. A record cannot be deleted: a host that held none ends with its record at the value the
    # run owner states the host registers (FDW_SCENARIO_DECLARED_REACH), active, which is how a host with no record behaves. Written only when the record differs.
    case $before in
      none)
        [ -n "${FDW_SCENARIO_DECLARED_REACH:-}" ] || { echo "STOP: the host held no record of DescriptionSearchReach, so remove needs the environment variable FDW_SCENARIO_DECLARED_REACH. It is not set. Nothing stands in for it, and nothing was changed."; exit 3; }
        if [ "$RECORD" = "on:$FDW_SCENARIO_DECLARED_REACH" ]; then put=""; else
          put=$(python3 -I -c 'import json,sys;print(json.dumps({"settingValue":sys.argv[1],"isActive":True}))' "$FDW_SCENARIO_DECLARED_REACH"); fi ;;
      on:*|off:*) if [ "$RECORD" = "$before" ]; then put=""; else
          put=$(python3 -I -c 'import json,sys;b=sys.argv[1];print(json.dumps({"settingValue":b.split(":",1)[1],"isActive":b.startswith("on:")}))' "$before"); fi ;;
      *) echo "STOP: $D/reach-before is in the old form ('$before'). Delete it and run remove again; the reach is then left as it is."; exit 3 ;;
    esac
    if [ -n "$put" ]; then
      call "$hs" PATCH /settings/server/DescriptionSearchReach "$put"
      [ "$LASTCODE" = 200 ] || refused "putting DescriptionSearchReach back"
      # Read back: the record must now be as wanted.
      record_of DescriptionSearchReach "$hs"
      case $before in none) want="on:$FDW_SCENARIO_DECLARED_REACH" ;; *) want=$before ;; esac
      [ "$RECORD" = "$want" ] || { echo "STOP: after putting DescriptionSearchReach back, the host holds '$RECORD', not '$want'."; exit 3; }
    fi
    rm -f "$D/reach-before"
  fi
  if [ -e "$MADE" ]; then
    for kind in user role; do   # users first: a role in use is not deleted
      mapfile -t lines < <(grep "^$kind " "$MADE")
      for line in "${lines[@]}"; do
        read -r _ t name <<< "$line"
        [ -n "${HDR[$t]:-}" ] || { echo "STOP: $name was made in the tenant $t, which is not one of the three given now."; exit 3; }
        call "${HDR[$t]}" DELETE "/${kind}s/$name"
        case $LASTCODE in 200|204|404) forget "$line" ;; *) refused "deleting the $kind $name" ;; esac
      done
    done
    rm -f "$MADE"
  else
    echo "nothing is recorded as made on this host: nothing deleted"
  fi
  for p in "${PEOPLE[@]}"; do rm -f "$D/token-$p" "$D/password-$p" "$D/first-$p"; done
  echo "files removed" ;;
esac
