using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Epic.OnlineServices;
using Auth=Epic.OnlineServices.Auth;
using Connect=Epic.OnlineServices.Connect;
using Custom=Epic.OnlineServices.CustomInvites;
using Social=Epic.OnlineServices.Friends;
using Platform=Epic.OnlineServices.Platform;
using User=Epic.OnlineServices.UserInfo;

namespace GoNuts.Accounts {
    internal sealed class EpicAccount:IAccount {
        readonly AccountContext ui;
        readonly string root;
        Platform.PlatformInterface eos;
        Auth.AuthInterface auth;
        Connect.ConnectInterface connect;
        Custom.CustomInvitesInterface custom;
        Social.FriendsInterface social;
        User.UserInfoInterface users;
        EpicAccountId eas;
        ProductUserId player;
        bool ownsSdk, disposed,busy,exchangeAttempted;
        ulong receivedId,acceptedId,expiryId,statusId;
        string display="",room="";
        readonly HashSet<string> handled=new HashSet<string>();
        readonly HashSet<string> awaiting=new HashSet<string>();
        internal EpicAccount(AccountContext context,string directory){ui=context;root=directory;}
        static string Setting(string key){return Environment.GetEnvironmentVariable("GO_NUTS_EPIC_"+key);}
        static string Text(Utf8String value){return value==null?"":value.ToString();}
        internal static Platform.InitializeOptions SdkOptions(){
            return new Platform.InitializeOptions{ProductName="Go Nuts",ProductVersion="2.0"};
        }
        void Report(string message){
            if(!disposed)ui.Update(display,message,player!=null&&player.IsValid());
        }
        bool Setup(){
            if(eos!=null)return true;
            string product=Setting("PRODUCT_ID"),deployment=Setting("DEPLOYMENT_ID"),sandbox=Setting("SANDBOX_ID");
            string client=Setting("CLIENT_ID"),secret=Setting("CLIENT_SECRET");
            if(new[]{product,deployment,sandbox,client,secret}.Any(String.IsNullOrWhiteSpace)){
                Report("Epic sign-in needs this game's Epic product, sandbox, deployment and client configuration.");return false;
            }
            string library=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"EOSSDK-Win64-Shipping.dll");
            if(!File.Exists(library)){
                Report("The Epic Online Services Windows runtime is missing from the platform directory.");return false;
            }
            var init=SdkOptions();Result r=Platform.PlatformInterface.Initialize(ref init);
            if(r!=Result.Success&&r!=Result.AlreadyConfigured){Report("Epic initialization: "+r);return false;}
            ownsSdk=r==Result.Success;
            string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Go Nuts","Epic cache");
            Directory.CreateDirectory(cache);
            var opt=new Platform.Options{ProductId=product,SandboxId=sandbox,DeploymentId=deployment,
                ClientCredentials=new Platform.ClientCredentials{ClientId=client,ClientSecret=secret},
                IsServer=false,CacheDirectory=cache,Flags=Platform.PlatformFlags.DisableOverlay,TickBudgetInMilliseconds=6};
            eos=Platform.PlatformInterface.Create(ref opt);
            if(eos==null){if(ownsSdk)Platform.PlatformInterface.Shutdown();ownsSdk=false;Report("Epic could not open the configured product.");return false;}
            auth=eos.GetAuthInterface();connect=eos.GetConnectInterface();social=eos.GetFriendsInterface();
            users=eos.GetUserInfoInterface();custom=eos.GetCustomInvitesInterface();
            var recv=new Custom.AddNotifyCustomInviteReceivedOptions();
            receivedId=custom.AddNotifyCustomInviteReceived(ref recv,null,OnReceived);
            var acc=new Custom.AddNotifyCustomInviteAcceptedOptions();
            acceptedId=custom.AddNotifyCustomInviteAccepted(ref acc,null,OnAccepted);
            var expiry=new Connect.AddNotifyAuthExpirationOptions();
            expiryId=connect.AddNotifyAuthExpiration(ref expiry,null,OnExpiring);
            var status=new Auth.AddNotifyLoginStatusChangedOptions();
            statusId=auth.AddNotifyLoginStatusChanged(ref status,null,OnAuthStatus);
            return true;
        }
        public void Login(bool interactive){
            if(disposed||busy||!Setup())return;
            if(player!=null&&player.IsValid()){Report("Signed in to Epic Games");return;}
            string exchange=Setting("EXCHANGE");
            var cred=new Auth.Credentials{Type=Auth.LoginCredentialType.PersistentAuth};
            if(!exchangeAttempted&&!String.IsNullOrEmpty(exchange)){
                exchangeAttempted=true;cred.Type=Auth.LoginCredentialType.ExchangeCode;cred.Token=exchange;
            }else if(interactive)cred.Type=Auth.LoginCredentialType.AccountPortal;
            var options=new Auth.LoginOptions{Credentials=cred,ScopeFlags=Auth.AuthScopeFlags.BasicProfile|Auth.AuthScopeFlags.FriendsList};
            busy=true;Report(interactive?"Opening Epic Games sign-in":"Checking Epic Games sign-in");
            auth.Login(ref options,null,delegate(ref Auth.LoginCallbackInfo result){
                if(disposed)return;
                if(result.ResultCode!=Result.Success){
                    busy=false;Report(interactive?"Epic sign-in: "+result.ResultCode:"Choose Sign in to connect your Epic account.");return;
                }
                eas=result.LocalUserId;
                ConnectAccount(false);
            });
        }
        void ConnectAccount(bool refresh){
            if(eas==null||!eas.IsValid())return;
            var opts=new Auth.CopyIdTokenOptions{AccountId=eas};
            Auth.IdToken? token;
            Result r=auth.CopyIdToken(ref opts,out token);
            if(r!=Result.Success||!token.HasValue){busy=false;player=null;Report("Epic identity token: "+r);return;}
            var login=new Connect.LoginOptions{Credentials=new Connect.Credentials{
                Type=ExternalCredentialType.EpicIdToken,Token=token.Value.JsonWebToken}};
            busy=true;
            connect.Login(ref login,null,delegate(ref Connect.LoginCallbackInfo res){
                if(disposed)return;
                if(res.ResultCode==Result.Success){Connected(res.LocalUserId);return;}
                if(!refresh&&res.ResultCode==Result.InvalidUser&&res.ContinuanceToken!=null){
                    var create=new Connect.CreateUserOptions{ContinuanceToken=res.ContinuanceToken};
                    connect.CreateUser(ref create,null,delegate(ref Connect.CreateUserCallbackInfo made){
                        if(disposed)return;
                        if(made.ResultCode==Result.Success)Connected(made.LocalUserId);
                        else {busy=false;player=null;Report("Epic game profile: "+made.ResultCode);}
                    });
                }else {busy=false;player=null;Report("Epic game sign-in: "+res.ResultCode);}
            });
        }
        void Connected(ProductUserId id){
            busy=false;player=id;display="Epic player";Report("Signed in to Epic Games");PublishInvite();
            var q=new User.QueryUserInfoOptions{LocalUserId=eas,TargetUserId=eas};
            users.QueryUserInfo(ref q,null,delegate(ref User.QueryUserInfoCallbackInfo result){
                if(disposed||eas==null||!eas.Equals(result.TargetUserId))return;
                string full=DisplayName(eas);if(full.Length>0){display=full;Report("Signed in to Epic Games");}
            });
        }
        string DisplayName(EpicAccountId target){
            var opt=new User.CopyUserInfoOptions{LocalUserId=eas,TargetUserId=target};
            User.UserInfoData? info;
            if(users.CopyUserInfo(ref opt,out info)!=Result.Success||!info.HasValue)return "";
            string result=Text(info.Value.DisplayNameSanitized);
            return result.Length>0?result:Text(info.Value.DisplayName);
        }
        void OnExpiring(ref Connect.AuthExpirationCallbackInfo data){
            if(!disposed&&!busy&&player!=null&&player.Equals(data.LocalUserId))ConnectAccount(true);
        }
        void OnAuthStatus(ref Auth.LoginStatusChangedCallbackInfo data){
            if(!disposed&&eas!=null&&eas.Equals(data.LocalUserId)&&data.CurrentStatus==LoginStatus.NotLoggedIn){
                player=null;eas=null;busy=false;display="";Report("Epic session ended. Choose Sign in to reconnect.");
            }
        }
        void OnReceived(ref Custom.OnCustomInviteReceivedCallbackInfo data){
            Offer(data.TargetUserId,data.LocalUserId,Text(data.CustomInviteId),Text(data.Payload),false);
        }
        void OnAccepted(ref Custom.OnCustomInviteAcceptedCallbackInfo data){
            Offer(data.TargetUserId,data.LocalUserId,Text(data.CustomInviteId),Text(data.Payload),true);
        }
        void Offer(ProductUserId sender,ProductUserId self,string id,string payload,bool accepted){
            if(disposed||player==null||!player.Equals(self)||String.IsNullOrEmpty(id)||handled.Contains(id)||!awaiting.Add(id))return;
            ui.Received(payload,delegate(bool joined){
                if(disposed||!awaiting.Remove(id)||!handled.Add(id))return;
                var opt=new Custom.FinalizeInviteOptions{LocalUserId=self,TargetUserId=sender,CustomInviteId=id,
                    ProcessingResult=joined?Result.Success:Result.Canceled};
                var result=custom.FinalizeInvite(ref opt);
                if(result!=Result.Success)Report("Epic invitation acknowledgment: "+result);
            },accepted);
        }
        public void SetRoom(string invite){room=AccountContext.RoomLink(invite)?invite:"";PublishInvite();}
        bool PublishInvite(){
            if(player==null||custom==null)return false;
            var opt=new Custom.SetCustomInviteOptions{LocalUserId=player,Payload=String.IsNullOrEmpty(room)?null:room};
            Result result=custom.SetCustomInvite(ref opt);
            if(result!=Result.Success){Report("Epic invite payload: "+result);return false;}
            return true;
        }
        public void Invite(Friend friend,string invite){
            if(player==null||friend==null||!AccountContext.RoomLink(invite))return;
            room=invite;if(!PublishInvite())return;
            ProductUserId target=ProductUserId.FromString(friend.Id);
            if(target==null||!target.IsValid())return;
            var send=new Custom.SendCustomInviteOptions{LocalUserId=player,TargetUserIds=new[]{target}};
            custom.SendCustomInvite(ref send,null,delegate(ref Custom.SendCustomInviteCallbackInfo res){
                Report(res.ResultCode==Result.Success?"Invitation sent to "+friend.Name:"Epic invitation: "+res.ResultCode);
            });
        }
        public void Friends(Action<List<Friend>> done){
            var list=new List<Friend>();
            if(player==null||eas==null){done(list);return;}
            EpicAccountId owner=eas;
            var opt=new Social.QueryFriendsOptions{LocalUserId=owner};
            social.QueryFriends(ref opt,null,delegate(ref Social.QueryFriendsCallbackInfo result){
                if(disposed)return;
                if(result.ResultCode!=Result.Success||player==null||!owner.Equals(eas)){done(list);return;}
                var countOptions=new Social.GetFriendsCountOptions{LocalUserId=owner};
                int count=social.GetFriendsCount(ref countOptions);
                var ids=new List<EpicAccountId>();
                for(int i=0;i<count;i++){
                    var index=new Social.GetFriendAtIndexOptions{LocalUserId=owner,Index=i};var id=social.GetFriendAtIndex(ref index);
                    if(id==null)continue;
                    var status=new Social.GetStatusOptions{LocalUserId=owner,TargetUserId=id};
                    if(social.GetStatus(ref status)==Social.FriendsStatus.Friends)ids.Add(id);
                }
                QueryBatch(ids,0,list,done);
            });
        }
        void QueryBatch(List<EpicAccountId> ids,int at,List<Friend> found,Action<List<Friend>> done){
            if(disposed)return;
            if(at>=ids.Count||player==null||eas==null){done(found);return;}
            var batch=ids.Skip(at).Take(Connect.ConnectInterface.QUERYEXTERNALACCOUNTMAPPINGS_MAX_ACCOUNT_IDS).ToArray();
            ProductUserId requester=player;
            var opt=new Connect.QueryExternalAccountMappingsOptions{LocalUserId=requester,AccountIdType=ExternalAccountType.Epic,
                ExternalAccountIds=batch.Select(v=>(Utf8String)v.ToString()).ToArray()};
            connect.QueryExternalAccountMappings(ref opt,null,delegate(ref Connect.QueryExternalAccountMappingsCallbackInfo result){
                if(disposed)return;
                if(result.ResultCode!=Result.Success||!requester.Equals(player)){done(found);return;}
                var missing=new List<KeyValuePair<EpicAccountId,Friend>>();
                foreach(var e in batch){
                    var mapping=new Connect.GetExternalAccountMappingsOptions{LocalUserId=requester,AccountIdType=ExternalAccountType.Epic,TargetExternalUserId=e.ToString()};
                    ProductUserId id=connect.GetExternalAccountMapping(ref mapping);if(id==null||!id.IsValid())continue;
                    var f=new Friend{Id=id.ToString(),Name=DisplayName(e)};
                    if(f.Name.Length==0){
                        f.Name="Epic friend "+e.ToString().Substring(0,6);missing.Add(new KeyValuePair<EpicAccountId,Friend>(e,f));
                    }
                    found.Add(f);
                }
                FillNames(missing,0,delegate{QueryBatch(ids,at+batch.Length,found,done);});
            });
        }
        void FillNames(List<KeyValuePair<EpicAccountId,Friend>> missing,int index,Action next){
            if(disposed)return;
            if(index>=missing.Count||eas==null){next();return;}
            var pair=missing[index];
            var opt=new User.QueryUserInfoOptions{LocalUserId=eas,TargetUserId=pair.Key};
            users.QueryUserInfo(ref opt,null,delegate(ref User.QueryUserInfoCallbackInfo result){
                if(disposed)return;
                if(eas!=null&&result.ResultCode==Result.Success){string n=DisplayName(pair.Key);if(n.Length>0)pair.Value.Name=n;}
                FillNames(missing,index+1,next);
            });
        }
        public void Tick(){if(!disposed&&eos!=null)eos.Tick();}
        public void Dispose(){
            if(disposed)return;disposed=true;
            if(custom!=null){
                if(receivedId!=0)custom.RemoveNotifyCustomInviteReceived(receivedId);
                if(acceptedId!=0)custom.RemoveNotifyCustomInviteAccepted(acceptedId);
            }
            if(connect!=null&&expiryId!=0)connect.RemoveNotifyAuthExpiration(expiryId);
            if(auth!=null&&statusId!=0)auth.RemoveNotifyLoginStatusChanged(statusId);
            if(eos!=null)eos.Release();
            if(ownsSdk)Platform.PlatformInterface.Shutdown();
        }
    }
}
