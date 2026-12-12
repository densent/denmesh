import asyncio
import json
import os
import sys
from pathlib import Path

import httpx

from schoolmospy import StudentClient

PROFILE_ID = 12345
PROFILE_FILE = Path(__file__).with_name("user_profile_info.txt")
PROFILE_ENDPOINT = "/api/family/web/v1/profile"


def load_token() -> str:
    env_token = os.environ.get("MOS_TOKEN", "").strip()
    if env_token:
        return env_token

    if not PROFILE_FILE.exists():
        return ""

    for line in PROFILE_FILE.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if line.lower().startswith("token="):
            return line.split("=", 1)[1].strip()

    return ""


def emit(ok: bool, code: str, status_code, title: str, message: str) -> None:
    print(
        json.dumps(
            {
                "ok": ok,
                "code": code,
                "status_code": status_code,
                "title": title,
                "message": message,
            },
            ensure_ascii=False,
        )
    )


async def check_token() -> int:
    token = load_token()
    if not token:
        emit(
            False,
            "NO_TOKEN",
            None,
            "Токен не указан",
            "Введите токен, чтобы продолжить.",
        )
        return 30

    client = StudentClient(token=token, profile_id=PROFILE_ID)
    url = f"{client.base_url}{PROFILE_ENDPOINT}"

    try:
        async with httpx.AsyncClient(
            headers=client.headers,
            timeout=client.timeout,
        ) as http_client:
            response = await http_client.get(url)
    except httpx.TimeoutException:
        emit(
            False,
            "TIMEOUT",
            None,
            "Сервер не отвечает",
            "Превышено время ожидания. Проверьте интернет и попробуйте снова.",
        )
        return 20
    except httpx.RequestError as error:
        emit(
            False,
            "NETWORK",
            None,
            "Нет связи с сервером",
            f"Не удалось подключиться к school.mos.ru: {error}",
        )
        return 20

    status = response.status_code

    if status == 200:
        emit(True, "OK", 200, "Токен действителен", "")
        return 0

    if status == 401:
        emit(
            False,
            "AUTH",
            401,
            "Ошибка авторизации",
            "Токен недействителен или истёк. Получите новый токен и попробуйте снова.",
        )
        return 10

    if status == 403:
        emit(
            False,
            "FORBIDDEN",
            403,
            "Доступ запрещён",
            "Сервер отклонил запрос. Проверьте, что токен получен для роли ученика.",
        )
        return 11

    if status == 404:
        emit(
            False,
            "NOT_FOUND",
            404,
            "Профиль не найден",
            "Сервер не нашёл профиль по указанному токену.",
        )
        return 12

    if status >= 500:
        emit(
            False,
            "SERVER",
            status,
            "Ошибка сервера",
            "Сервер school.mos.ru временно недоступен. Попробуйте позже.",
        )
        return 13

    details = response.text.strip()
    if len(details) > 300:
        details = details[:300] + "…"

    emit(
        False,
        "HTTP",
        status,
        f"Ошибка запроса ({status})",
        details or "Сервер вернул неожиданный ответ.",
    )
    return 14


def main() -> int:
    try:
        return asyncio.run(check_token())
    except Exception as error:  # noqa: BLE001
        emit(
            False,
            "UNEXPECTED",
            None,
            "Ошибка проверки токена",
            f"{type(error).__name__}: {error}",
        )
        return 40


if __name__ == "__main__":
    sys.exit(main())
