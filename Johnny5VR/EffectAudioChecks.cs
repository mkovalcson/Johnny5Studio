namespace Johnny5VR;
internal static class EffectAudioChecks
{
    internal static void Run()
    {
        string root=Directory.CreateTempSubdirectory("J5EffectAudio-").FullName;int checks=0;
        void Check(bool okay,string message){if(!okay)throw new InvalidOperationException(message);checks++;Console.WriteLine("PASS: "+message);}
        try
        {
            string audio=Path.Combine(root,"Library","Audio");Directory.CreateDirectory(audio);
            foreach(string name in new[]{"Laser_Fire.wav","Laser_Medium.wav","Laser_Heavy.wav","Beam_In.wav","Beam_Out.wav"})File.WriteAllBytes(Path.Combine(audio,name),[]);
            EffectCue[] cues=[new("FireLaser",1,"{\"shots\":4,\"interval\":0.5,\"sound\":\"medium\",\"volume\":72}")];
            var played=new List<(string File,double Volume)>();using var player=new EffectAudioPlayer((file,volume)=>played.Add((Path.GetFileName(file),volume)));
            void Step(double time,bool running=true,int epoch=1)=>player.Step(cues,time,running,true,root,epoch);
            Step(0,false);Step(.9);Step(1.8);
            Check(played.Count==2&&played.All(s=>s==("Laser_Medium.wav",72)),"A 900 ms late frame triggers both crossed shots with their selected sound and volume.");
            Step(1.8);Step(2.8);Check(played.Count==4,"Each burst shot triggers once, including shots more than 100 ms old.");
            Step(2.8,false);Step(2.8);Check(played.Count==4,"Pause/resume at the same position does not replay sounds.");
            Step(0,false,2);Step(.9,true,2);Step(.95,false,2);Step(1.8,true,2);Check(played.Count==6,"The first resumed frame catches cues since the paused position rather than dropping them.");
            int before=played.Count;Step(.8,true,2);Check(played.Count==before,"A backward scrub does not emit a backlog of historical sounds.");
            Step(1.4,true,2);Check(played.Count==before+1,"Forward playback after a backward scrub triggers the crossed shot again.");
            Step(2.8,true,3);Check(played.Count==before+5,"A restarted playback epoch includes every shot even when its first frame is late.");
            EffectCue[] zero=[new("FireLaser",0,"{\"shots\":1}")];
            player.Step(zero,.4,true,true,root,4);int atZero=played.Count;player.Step(zero,.5,true,true,root,4);
            Check(atZero==before+6&&played.Count==atZero,"A delayed first preview frame plays a time-zero sound exactly once.");
            player.Step(cues,100,true,true,root,5,startPosition:100);Check(played.Count==atZero,"An explicit forward-seek origin does not replay earlier cues.");
            EffectCue[] carried=[new("UrdfBeam",-3,"{\"direction\":\"Out\"}"),new("FireLaser",-.5,"{\"shots\":1}")];
            player.Step(carried,.2,true,true,root,6);Check(played.Count==atZero,"Negative carried cues do not replay their sounds in the next sequence.");
            EffectCue[] mixed=[new("UrdfBeam",2,"{\"sound\":\"default\",\"direction\":\"Out\"}"),new("FireLaser",1,"{\"shots\":1}")];
            player.Step(mixed,0,false,true,root,7);player.Step(mixed,2.5,true,true,root,7);
            Check(played.TakeLast(2).Select(s=>s.File).SequenceEqual(new[]{"Laser_Fire.wav","Beam_Out.wav"}),"A late frame schedules laser and transporter audio in timeline order.");
            before=played.Count;EffectCue[] silent=[new("FireLaser",1,"{\"shots\":1}"),new("UrdfBeam",1,"{\"sound\":\"none\"}")];
            player.Step(silent,0,false,false,root,8);player.Step(silent,2,true,false,root,8);
            Check(played.Count==before,"Hidden lasers and explicitly muted beams remain silent.");
            player.Dispose();player.Step(zero,.3,true,true,root,9);Check(played.Count==before+1,"A new session can trigger time-zero audio after the old session is disposed.");
            int zeroCount=0;using var idle=new EffectAudioPlayer((_,_)=>zeroCount++);
            idle.Step(zero,0,false,true,root,10);idle.Step(zero,0,false,true,root,10);idle.Step(zero,.5,true,true,root,10);
            Check(zeroCount==1,"An idle paused preview preserves the time-zero cue for the first playback frame.");
            idle.Step(zero,.5,false,true,root,10);idle.Step(zero,.6,true,true,root,10);
            Check(zeroCount==1,"Resuming the same playback does not retrigger its time-zero cue.");
            int exactCount=0;using var exact=new EffectAudioPlayer((_,_)=>exactCount++);
            exact.Step(zero,0,true,true,root,11);exact.Step(zero,0,false,true,root,11);exact.Step(zero,.2,true,true,root,11);
            Check(exactCount==1,"Pausing immediately at time zero cannot retrigger a sound that already played.");
            Console.WriteLine($"PASS: {checks} effect-audio scheduling checks; no audio device required.");
        }
        finally
        {
            if(Path.GetFileName(root).StartsWith("J5EffectAudio-",StringComparison.Ordinal)&&ServoAnimator.ConfigurationPaths.IsWithin(Path.GetTempPath(),root))Directory.Delete(root,true);
        }
    }
}


