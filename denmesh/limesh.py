from datetime import datetime, date, timedelta
from schoolmospy import StudentClient
from pathlib import Path
import asyncio
import httpx
import json
import sys

PROFILE_ID = 12345


def load_token(path: str = "user_profile_info.txt") -> str:
    file = Path(path)
    if not file.exists():
        raise FileNotFoundError(f"Файл {path} не найден. Создайте его с полем token.")

    info = {}
    for line in file.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        if "=" not in line:
            continue
        key, value = line.split("=", 1)
        info[key.strip()] = value.strip()

    token = info.get("token")
    if not token:
        raise ValueError("В файле должен быть указан token")

    return token


def parse_date(value: str) -> date:
    parts = value.strip().split("-")
    if len(parts) != 3:
        raise ValueError("Дата должна быть в формате 2026-12-9")

    year, month, day = (int(part) for part in parts)
    return date(year, month, day)


async def get_me_raw(client):
    url = f"{client.base_url}/api/family/web/v1/profile"
    headers = client.headers

    async with httpx.AsyncClient(headers=headers, timeout=client.timeout) as http_client:
        resp = await http_client.get(url)
        if resp.status_code == 200:
            return resp.json()
        else:
            text = await resp.aread()
            raise Exception(f"Ошибка получения профиля: {resp.status_code} - {text.decode()}")


async def get_events_raw(client, from_date: datetime, to_date: datetime, contingent_guid: str):
    url = f"{client.base_url}/api/eventcalendar/v1/api/events"
    headers = {
        **client.headers,
        "X-Mes-Role": "student",
    }
    params = {
        "begin_date": from_date.strftime("%Y-%m-%d"),
        "end_date": to_date.strftime("%Y-%m-%d"),
        "person_ids": contingent_guid,
        "expand": "marks,homework,absence_reason_id,health_status,nonattendance_reason_id",
        "source_types": "PLAN,AE,EC,EVENTS,AFISHA,ORGANIZER,OLYMPIAD,PROF",
    }

    async with httpx.AsyncClient(headers=headers, timeout=client.timeout) as http_client:
        resp = await http_client.get(url, params=params)
        if resp.status_code != 200:
            text = await resp.aread()
            raise Exception(f"Ошибка получения событий: {resp.status_code} - {text.decode()}")
        data = resp.json()
        return data.get("response", data) if isinstance(data, dict) else data


async def info_profile(client):
    raw_profile = await get_me_raw(client)

    profile_data = raw_profile.get("profile", {})
    first_name = profile_data.get("first_name", "")
    last_name = profile_data.get("last_name", "")
    email = profile_data.get("email")

    print(f"Имя: {first_name} {last_name}")
    print(f"Email: {email if email else 'не указан'}")


async def build_day_data(client, target_date: date):
    raw_profile = await get_me_raw(client)
    children = raw_profile.get("children", [])
    if not children:
        raise Exception("В профиле нет данных о ребёнке")
    contingent_guid = children[0].get("contingent_guid")

    start_dt = datetime(target_date.year, target_date.month, target_date.day)

    events = await get_events_raw(client, start_dt, start_dt, contingent_guid)

    hw_obj = await client.homeworks.get(from_date=start_dt, to_date=start_dt)
    homeworks = hw_obj.payload

    hw_index = {}
    for hw in homeworks:
        has_cdz = any(m.type == "test_spec_binding" for m in hw.materials)
        has_attachments = any(m.type == "attachments" for m in hw.materials)
        key = (hw.subject_id, str(hw.date))
        hw_index[key] = {
            "has_cdz": has_cdz,
            "has_attachments": has_attachments,
            "is_done": hw.is_done,
        }

    structured = []
    for event in events:
        hw = event.get("homework") if isinstance(event.get("homework"), dict) else {}
        hw_desc = hw.get("descriptions", [])

        subject_id = event.get("subject_id")
        key = (subject_id, str(target_date))
        flags = hw_index.get(key, {})

        room_name = event.get("room_name")
        room_number = event.get("room_number")
        room = f"{room_name} ({room_number})" if room_number else room_name

        item = {
            "subject": event.get("subject_name") or "-",
            "start": event.get("start_at"),
            "finish": event.get("finish_at"),
            "room": room or "-",
            "cancelled": event.get("cancelled", False),
            "replaced": event.get("replaced", False),
            "lesson_type": event.get("lesson_type"),
            "homework": "; ".join(hw_desc) if hw_desc else "не задано",
            "has_cdz": flags.get("has_cdz", False),
            "has_attachments": flags.get("has_attachments", False),
            "is_done": flags.get("is_done", False),
        }
        structured.append(item)

    return structured


async def save_day_json(client, target_date, filename):
    try:
        data = await build_day_data(client, target_date)
        with open(filename, "w", encoding="utf-8") as f:
            json.dump(data, f, ensure_ascii=False, indent=2)
        print(f"Сохранено: {filename} ({len(data)} предметов)")
    except Exception as e:
        print(f"Не удалось сохранить {filename}: {e}")
        with open(filename, "w", encoding="utf-8") as f:
            json.dump([], f, ensure_ascii=False)


async def main():
    token = load_token()
    client = StudentClient(token=token, profile_id=PROFILE_ID)

    if len(sys.argv) > 1:
        target_date = parse_date(sys.argv[1])
    else:
        target_date = date.today()

    tomorrow = target_date + timedelta(days=1)

    await save_day_json(client, target_date, "today.json")
    await save_day_json(client, tomorrow, "tomorrow.json")


asyncio.run(main())
