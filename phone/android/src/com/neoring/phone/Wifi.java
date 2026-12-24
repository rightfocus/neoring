package com.neoring.phone;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import java.io.IOException;
import java.net.DatagramSocket;
import java.net.Socket;

/** Ведёт обмен с компьютером через Wi-Fi, даже если Android предпочитает мобильный интернет. */
final class Wifi {
    @SuppressWarnings("deprecation")
    /** Возвращает номер сети Wi-Fi или 0, если её нет. */
    static long use(Context c) {
        ConnectivityManager m = c.getSystemService(ConnectivityManager.class);
        Network wifi = null;
        for (Network n : m.getAllNetworks()) {
            NetworkCapabilities k = m.getNetworkCapabilities(n);
            if (k != null && !k.hasTransport(NetworkCapabilities.TRANSPORT_VPN) && (k.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) || k.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET))) wifi = n;
        }
        Network w = wifi;
        // Без Wi-Fi остаётся раздача с самого телефона. Для адресов из интернета Proto к Wi-Fi не привязывается.
        Proto.net = w == null ? null : new Proto.Net() {
            @Override public void bind(Socket s) throws IOException { w.bindSocket(s); }
            @Override public void bind(DatagramSocket s) throws IOException { w.bindSocket(s); }
        };
        return w == null ? 0 : w.getNetworkHandle();
    }
}
