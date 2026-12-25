package com.neoring.phone;

/** Строка из QR-кода: NR1/код/адрес дома/адрес для интернета. Адреса могут быть пустыми. */
final class Pairing {
    /** Возвращает {код, дом, интернет} или null, если строка не наша. */
    static String[] parse(String s) {
        String[] p = s == null || s.length() > 200 ? new String[0] : s.split("/", -1);
        if (p.length != 4 || !p[0].equals("NR1") || !p[1].equals(Proto.cleanCode(p[1]))) return null;
        String host = "([A-Za-z0-9.-]{1,100}(:\\d{1,5})?)?";
        return p[2].matches(host) && p[3].matches(host) ? new String[]{p[1], p[2], p[3]} : null;
    }
    // Домашний адрес может смениться, поэтому это подсказка, а не адрес, введённый вручную.
    static Devices.Pc device(String[] p) { Devices.Pc d = new Devices.Pc(); d.code = p[0]; d.last = p[1]; d.wan = p[2]; return d; }
}
