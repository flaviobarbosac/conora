"""Seed a local two-person family (Bia + Lucas) for the presentation video screens.

Local development only: talks to the local API (default http://localhost:5080).
Usage: python tools/seed-video.py [api_url]
"""
import json
import random
import sys
import urllib.error
import urllib.request

API = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5080").rstrip("/")
YM = "2026-10"

# Local-only demo credentials (never used outside localhost).
PASSWORD = "Video-Conora-2026!"
BIA = {"name": "Bia Andrade", "email": "bia.video@conora.local"}
LUCAS = {"name": "Lucas Andrade", "email": "lucas.video@conora.local"}


def call(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(API + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req) as resp:
            raw = resp.read()
            return resp.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as err:
        return err.code, err.read().decode(errors="replace")


def check(label, status, res):
    print(label, status, "" if status < 300 else str(res)[:300])


def fake_cpf(seed):
    """Synthetic CPF with valid check digits, deterministic per person."""
    rnd = random.Random(seed)
    digits = [rnd.randint(0, 9) for _ in range(9)]
    for size in (9, 10):
        total = sum(d * w for d, w in zip(digits, range(size + 1, 1, -1)))
        rest = (total * 10) % 11
        digits.append(0 if rest == 10 else rest)
    s = "".join(map(str, digits))
    return f"{s[:3]}.{s[3:6]}.{s[6:9]}-{s[9:]}"


def login(person, seed):
    status, res = call("POST", "/auth/register", {
        "name": person["name"], "email": person["email"], "cpf": fake_cpf(seed), "password": PASSWORD})
    check("register " + person["name"], status, res)
    status, auth = call("POST", "/auth/login", {"email": person["email"], "password": PASSWORD})
    check("login " + person["name"], status, auth)
    return auth["accessToken"]


def setup_person(token, person, gross, inss, ir):
    status, res = call("POST", "/diagnosis/income-sources", {
        "name": "Salário", "competenceYm": YM, "gross": gross, "inss": inss, "ir": ir, "tithe": 0}, token)
    check("income source " + person["name"], status, res)
    check("profile", *call("PUT", "/family/profile", {"name": person["name"]}, token))
    check("onboarding", *call("POST", "/family/onboarding/complete", None, token))
    status, acc = call("POST", "/accounts", {"name": "Conta corrente", "kind": 0}, token)
    check("account " + person["name"], status, acc)
    return acc["id"] if isinstance(acc, dict) else None


def categories(token):
    # Category ids are per user, so each person posts with their own map.
    status, cats = call("GET", "/categories", token=token)
    return {c["code"]: c["id"] for c in cats if c.get("code")}


def add_entries(token, account_id, entries):
    cat = categories(token)
    # (type, amount, day, description, category code)
    for etype, amount, day, desc, code in entries:
        body = {"type": etype, "amount": amount, "occurredAt": f"{YM}-{day:02d}T12:00:00Z",
                "description": desc, "competenceYm": YM, "accountId": account_id,
                "categoryId": cat.get(code)}
        status, res = call("POST", "/entries", body, token)
        if status >= 300:
            print("entry", desc, status, str(res)[:200])


def main():
    bia = login(BIA, "bia-video")
    lucas = login(LUCAS, "lucas-video")

    # Bia owns the family and invites Lucas by QR code.
    status, qr = call("POST", "/family/invites/qr", None, bia)
    check("qr invite", status, qr)
    status, res = call("POST", f"/family/invites/{qr['token']}/accept", None, lucas)
    check("lucas accepts", status, res)

    bia_acc = setup_person(bia, BIA, 6200, 653.27, 412.18)
    lucas_acc = setup_person(lucas, LUCAS, 5100, 518.07, 249.36)

    add_entries(bia, bia_acc, [
        (1, 5134.55, 5, "Salário", "INC_SALARY"),
        (0, 1850.00, 5, "Aluguel", "ESS_RENT"),
        (0, 215.30, 22, "Conta de luz", "ESS_POWER"),
        (0, 119.90, 10, "Internet", "ESS_INTERNET"),
        (0, 650.00, 10, "Mensalidade escolar", "ESS_SCHOOL"),
        (0, 55.90, 14, "Streaming", "SOC_STREAM"),
        (0, 248.60, 15, "Feira e hortifruti", "ESS_FAIR"),
        (0, 89.90, 4, "Delivery — pizza", "SOC_DELIVERY"),
        (0, 112.50, 11, "Delivery — japonês", "SOC_DELIVERY"),
        (0, 96.40, 18, "Delivery — hambúrguer", "SOC_DELIVERY"),
    ])
    add_entries(lucas, lucas_acc, [
        (1, 4332.57, 5, "Salário", "INC_SALARY"),
        (0, 87.00, 22, "Mercado", "ESS_MARKET"),
        (0, 640.00, 7, "Supermercado do mês", "ESS_MARKET"),
        (0, 320.00, 12, "Combustível", "ESS_FUEL"),
        (0, 92.70, 15, "Farmácia", "ESS_MEDS"),
        (0, 74.00, 6, "Delivery — açaí", "SOC_DELIVERY"),
        (0, 138.60, 13, "Delivery — domingo", "SOC_DELIVERY"),
        (0, 92.10, 20, "Delivery — lanche", "SOC_DELIVERY"),
    ])

    seed_plan(bia)


def seed_plan(bia):
    cat = categories(bia)
    plan = {"ESS_RENT": 1850, "ESS_MARKET": 900, "ESS_POWER": 230, "ESS_INTERNET": 120,
            "ESS_SCHOOL": 650, "ESS_FUEL": 400, "SOC_STREAM": 60, "ESS_MEDS": 150,
            "ESS_FAIR": 300, "SOC_DELIVERY": 300}
    lines = [{"categoryId": cat[c], "plannedAmount": v} for c, v in plan.items() if c in cat]
    check("budget", *call("PUT", f"/budgets/{YM}", {"mode": 0, "lines": lines}, bia))

    status, res = call("POST", "/life-projects/", {
        "name": "Viagem de julho", "goalAmount": 6000, "dueDate": "2027-07-01T00:00:00Z",
        "contributionStartYm": "2026-11", "scope": 1, "categoryId": cat.get("LIFE_TRIP")}, bia)
    check("life project", status, res)


if __name__ == "__main__":
    main()
