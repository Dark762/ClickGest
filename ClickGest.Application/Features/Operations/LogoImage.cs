namespace ClickGest.Application.Features.Operations;

// Bounded baseline JPEG only. No external URL, image decoder or remote file access.
public sealed record DocumentLogo(byte[] Bytes,int Width,int Height)
{
    public static DocumentLogo? Parse(byte[]? bytes)
    {
        if(bytes is null||bytes.Length is <20 or >524288||bytes[0]!=255||bytes[1]!=216||bytes[^2]!=255||bytes[^1]!=217)return null;
        int offset=2,width=0,height=0;
        while(offset+4<bytes.Length)
        {
            if(bytes[offset++]!=255)return null;
            while(offset<bytes.Length&&bytes[offset]==255)offset++;
            if(offset+2>=bytes.Length)return null;
            var marker=bytes[offset++];
            int length=(bytes[offset]<<8)|bytes[offset+1];
            if(length<2||offset+length>bytes.Length)return null;
            if(marker==192)
            {
                if(length!=17||bytes[offset+2]!=8||bytes[offset+7]!=3)return null;
                height=(bytes[offset+3]<<8)|bytes[offset+4];width=(bytes[offset+5]<<8)|bytes[offset+6];
                if(width is <1 or >1200||height is <1 or >1200)return null;
            }
            else if(marker is >=193 and <=207 and not 196 and not 204)return null;
            if(marker==218)return width>0&&height>0?new(bytes,width,height):null;
            offset+=length;
        }
        return null;
    }
}
public sealed record LogoInput(Guid OperationId,byte[]? Bytes);
