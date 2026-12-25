package com.neoring.phone;

import android.app.job.JobParameters;
import android.app.job.JobService;

public class SendJob extends JobService {
    @Override public boolean onStartJob(JobParameters p) {
        new Thread(() -> {
            Outbox.flush(this);
            jobFinished(p, p.getJobId() == 1 && Outbox.pending(this) && !Outbox.code(this).isEmpty());
        }).start();
        return true;
    }
    @Override public boolean onStopJob(JobParameters p) { return p.getJobId() == 1; }
}
