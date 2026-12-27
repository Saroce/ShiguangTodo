package io.github.saroce.shiguangtodo;

import android.app.Activity;
import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Build;
import android.provider.Settings;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** One system alarm for the earliest reminder, including when the activity has gone away. */
public final class Reminders extends BroadcastReceiver {
    private static final String CHANNEL = "tasks";
    private static final int FLAGS = PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT;

    static void enable(Activity activity) {
        NotificationManager manager = activity.getSystemService(NotificationManager.class);
        if (manager.getNotificationChannel(CHANNEL) == null) {
            // For targetSdk 30 the first foreground channel creation triggers Android 13's prompt.
            NotificationChannel channel = new NotificationChannel(CHANNEL, "任务与计时提醒", NotificationManager.IMPORTANCE_HIGH);
            channel.setLockscreenVisibility(Notification.VISIBILITY_PRIVATE);
            manager.createNotificationChannel(channel);
        } else if (!enabled(activity)) {
            Intent settings = new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                    .putExtra(Settings.EXTRA_APP_PACKAGE, activity.getPackageName());
            if (settings.resolveActivity(activity.getPackageManager()) != null) activity.startActivity(settings);
        }
    }
    static boolean enabled(Context context) {
        NotificationManager manager = context.getSystemService(NotificationManager.class);
        NotificationChannel channel = manager.getNotificationChannel(CHANNEL);
        return channel != null && manager.areNotificationsEnabled() && channel.getImportance() != NotificationManager.IMPORTANCE_NONE;
    }

    static synchronized boolean schedule(Context context, String json) {
        try {
            return replace(context, new JSONArray(json), false);
        } catch (JSONException | RuntimeException error) { return false; }
    }
    @Override public void onReceive(Context context, Intent intent) {
        synchronized (Reminders.class) {
            try {
                String saved = context.getSharedPreferences(CHANNEL, Context.MODE_PRIVATE).getString("queue", "[]");
                replace(context, new JSONArray(saved), true);
            } catch (JSONException | RuntimeException ignored) {}
        }
    }

    private static boolean replace(Context context, JSONArray items, boolean deliver) throws JSONException {
        long now = System.currentTimeMillis(), first = Long.MAX_VALUE;
        JSONArray future = new JSONArray(), ready = new JSONArray();
        for (int i = 0; i < items.length(); i++) {
            JSONObject item = items.getJSONObject(i);
            long at = item.getLong("at");
            if (at > now) {
                first = Math.min(at, first);
                future.put(item);
            } else if (deliver && at > now - 86400000L) ready.put(item);
        }
        SharedPreferences prefs = context.getSharedPreferences(CHANNEL, Context.MODE_PRIVATE);
        if (!prefs.edit().putString("queue", future.toString()).commit()) return false;

        AlarmManager alarms = context.getSystemService(AlarmManager.class);
        PendingIntent alarm = PendingIntent.getBroadcast(context, 0, new Intent(context, Reminders.class), FLAGS);
        if (future.length() == 0) alarms.cancel(alarm);
        else if (Build.VERSION.SDK_INT < 31) alarms.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, first, alarm);
        else alarms.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, first, alarm);

        if (ready.length() != 0 && enabled(context)) {
            // After a long sleep, group missed reminders instead of flooding the notification shade.
            if (ready.length() > 4) show(context, "summary", "拾光 Todo", ready.length() + " 项提醒已到时间");
            else for (int i = 0; i < ready.length(); i++) {
                JSONObject item = ready.getJSONObject(i);
                show(context, item.optString("id"), item.optString("title", "拾光 Todo"), item.optString("body", ""));
            }
        }
        return true;
    }
    private static void show(Context context, String id, String title, String body) {
        Intent launch = new Intent(context, MainActivity.class)
                .setFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        int icon = R.drawable.notification;
        Notification publicView = new Notification.Builder(context, CHANNEL)
                .setSmallIcon(icon).setContentTitle("拾光 Todo").setContentText("你有新的提醒").build();
        Notification note = new Notification.Builder(context, CHANNEL)
                .setSmallIcon(icon).setContentTitle(title).setContentText(body)
                .setVisibility(Notification.VISIBILITY_PRIVATE).setPublicVersion(publicView)
                .setContentIntent(PendingIntent.getActivity(context, 0, launch, FLAGS))
                .setAutoCancel(true).build();
        context.getSystemService(NotificationManager.class).notify(id, 1, note);
    }
}
