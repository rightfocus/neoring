package com.neoring.phone;

import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Достаёт из уведомления об оплате сумму в гривнах и магазин. Только расчёт, без Android: проверяется на компьютере. */
final class PayText {
    final long cents; final String shop;
    private PayText(long cents, String shop) { this.cents = cents; this.shop = shop; }

    private static Pattern p(String s) { return Pattern.compile(s, Pattern.CASE_INSENSITIVE | Pattern.UNICODE_CASE); }
    private static final String NUM = "(\\d{1,3}(?:[ \u00A0\u202F'’,]\\d{3})+(?:[.,]\\d{1,2})?|\\d+(?:[.,]\\d{1,2})?)(?![\\d])", CUR = "(?:₴|грн|uah|гривн[а-яіїє]*)";
    private static final Pattern SUM = p("(?<![\\d.,*•])(?:" + CUR + "\\.?[ \u00A0]?" + NUM + "|" + NUM + "[ \u00A0\u202F]?" + CUR + "(?!\\p{L})\\.?)");
    /** Поступления, отказы, коды, реклама и напоминания: это не траты. */
    private static final Pattern NOT = p("зарахув|поповнен|надходж|надійш|зачислен|пополнен|поступлен|поступил|отрима|получ[ие]|повернен|повернут|возврат|возвращ|refund|received|credited|cash ?back|к[еэ]шб[еэ]к"
            + "|відхил|отклон|declin|недостат|не вдал|не удал|неуспіш|неуспеш|failed|скасован|отмен[её]н|cancel|(?<!\\p{L})(?:код|code|cvv|otp)(?!\\p{L})|пароль|password"
            + "|акці[яїйю]|(?<!\\p{L})акци[яийю]|знижк|скидк|розіграш|розыгрыш|виграй|выиграй|нагад|напомин|оплатіть|сплатіть|оплатите|заборгован|задолжен|до сплати|к оплате|підтверд[іи]т|подтвердите");
    private static final Pattern SPENT = p("оплат|оплач|сплач|списан|покупк|купівл|розрахун|витрат|purchase|paid|payment|spent|visa|mastercard");
    private static final Pattern LEFT = p("(?<!\\p{L})(?:бал|залиш|остат|доступн|ліміт|лимит|balance|available)[^\\d\\n]{0,24}$");
    private static final Pattern PLAIN = p("(?:google|samsung|apple)? ?(?:pay|wallet|кошел[её]к|гаманець)|приват ?24|privat ?24|(?:успішна |успешная )?(?:оплата|покупка|купівля|списання|списание|операція|операция|платіж|платеж|розрахунок|payment|purchase)(?: (?:карткою|картой|успішна|успешна|телефоном))*[.!:]?|.*(?:банк|bank)");

    /** null, если это не похоже на оплату или в ней нет гривен. */
    static PayText read(String title, String text, String app) {
        title = clean(title); text = clean(text);
        if (title.equalsIgnoreCase(clean(app))) title = ""; // название банка вместо магазина
        String all = title + "\n" + text;
        if (NOT.matcher(all).find()) return null;
        Matcher m = SUM.matcher(all);
        while (m.find()) {
            if (LEFT.matcher(all.substring(0, m.start())).find()) continue; // это остаток на карте
            String before = all.substring(all.lastIndexOf('\n', m.start() - 1) + 1, m.start()).trim();
            if (before.equals("+") || !before.matches("[-−–]?") && !SPENT.matcher(all).find()) return null;
            long v = cents(m.group(1) != null ? m.group(1) : m.group(2));
            if (v <= 0 || v > 100_000_000_00L) return null;
            int end = all.indexOf('\n', m.end());
            return new PayText(v, shop(title, m.start() < title.length(), before, all.substring(m.end(), end < 0 ? all.length() : end), end < 0 ? "" : all.substring(end + 1)));
        }
        return null;
    }
    private static String clean(String s) { return s == null ? "" : s.replace("\r", "").replaceAll("[ \\t\u200B\u200E\u200F]+", " ").replaceAll(" ?\\n+ ?", "\n").trim(); }
    static long cents(String s) {
        Matcher m = Pattern.compile("(.*?)(?:[.,](\\d{1,2}))?").matcher(s);
        if (!m.matches()) return -1;
        String a = m.group(1).replaceAll("\\D", ""), b = m.group(2) == null ? "00" : m.group(2).length() == 1 ? m.group(2) + "0" : m.group(2);
        return a.length() > 10 ? -1 : Long.parseLong(a + b);
    }
    private static String shop(String title, boolean inTitle, String before, String after, String next) {
        if (!inTitle && !title.isEmpty() && !PLAIN.matcher(title).matches()) return cut(title);
        String s = tidy(after);
        if (s.isEmpty()) s = tidy(p("(?:на суму|на сумму|сума|сумма)[: ]*$").matcher(before.replaceAll("^[-−–]$", "")).replaceAll(""));
        if (s.isEmpty() && !next.isEmpty()) s = tidy(next.split("\n")[0]);
        return cut(s);
    }
    private static String tidy(String s) {
        s = SPENT.matcher(s).find() && s.split(" ").length == 1 ? "" : s;
        Matcher left = p("(?<!\\p{L})(?:бал|залиш|остат|доступн|ліміт|лимит|balance|available)").matcher(s);
        if (left.find()) s = s.substring(0, left.start());
        s = p("(?:карт[а-яіїє]*|card|visa|mastercard|with|з картки|с карты)?[ ]*[\\d*•·]*[*•·]{1,}[ ]?\\d{2,4}").matcher(s).replaceAll(" ").replaceAll("\\b\\d{1,2}[:.]\\d{2}(?:[:.]\\d{2,4})?\\b", " ")
                .trim();
        return p("^(?:[\\s.,:;–—-]|(?:оплата|покупка|купівля|списання|списание|в магазині|в магазине|магазин|with|at|в|у|на)(?= ))+").matcher(s).replaceAll("").replaceAll("[\\s.,:;(–—-]+$", "").replaceAll("\\s+", " ").trim();
    }
    private static String cut(String s) { return s.length() > 80 ? s.substring(0, 80).trim() : s; }
}
