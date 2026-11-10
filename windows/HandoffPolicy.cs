/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
internal static class HandoffPolicy {
  internal const int FirstFrameDeadlineMs=1500;
  internal const int FocusSettleMs=500;
  internal const double WorkspaceWaitSeconds=8;
  // Windows may briefly keep the launcher's origin window active after Show.
  internal static bool FocusLeft(double elapsedMs,bool acquiredFocus,bool unrelatedForeground,bool originalForeground){
    return elapsedMs>=FocusSettleMs&&unrelatedForeground&&(acquiredFocus||!originalForeground);
  }
  internal static double Duration(double seconds){return !Double.IsNaN(seconds)&&!Double.IsInfinity(seconds)&&seconds>=1?seconds:10;}
  internal static double Deadline(double seconds){return Duration(seconds)+4;}
  internal static bool CanReveal(bool workspaceReady,bool windowReady){return workspaceReady&&windowReady;}
  internal static double ColdDeadline(double durationSeconds,double? skippedAt){
    return Math.Min(Duration(durationSeconds),skippedAt??Double.PositiveInfinity)+WorkspaceWaitSeconds;
  }
  internal static bool Release(double elapsedSeconds,bool filmEnded,bool canReveal,double durationSeconds=10,double? skippedAt=null){
    return (filmEnded&&canReveal)||elapsedSeconds>=ColdDeadline(durationSeconds,skippedAt);
  }
  internal static void Verify(){
    if(Release(9,false,true))throw new Exception("A ready workspace must not cut playback short");
    if(Release(10,true,CanReveal(false,true))||Release(10,true,CanReveal(true,false)))throw new Exception("Wait for the workspace and its window");
    if(!Release(10,true,true)||!Release(18,false,false))throw new Exception("Handoff release regression");
    if(Release(1,true,false,120,1)||!Release(2,true,true,120,1)||!Release(9,true,false,120,1))throw new Exception("Skip must wait for readiness with its own deadline");
    if(Release(14,false,true,24.61)||!Release(32.61,false,false,24.61)||ColdDeadline(10,13)!=18||Duration(Double.NaN)!=10)throw new Exception("Video duration deadline regression");
    if(Release(120,false,true,180)||Deadline(180)!=184||ColdDeadline(180,null)!=188)throw new Exception("Long video must not be truncated by the watchdog");
    if(FocusLeft(52,true,true,true)||FocusLeft(800,false,true,true)||FocusLeft(800,true,false,false))throw new Exception("Premature focus dismissal");
    if(!FocusLeft(800,true,true,true)||!FocusLeft(800,false,true,false))throw new Exception("Real focus loss must still dismiss the overlay");
    Console.WriteLine("PASS: ready, late-ready, skip, missing window, hard deadline and focus handoff");
  }
}
